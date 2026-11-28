
(() => {
 const native=!!window.chrome?.webview;if(native)document.documentElement.dataset.native='true';
 const catalogue=[
 ['yandex','Yandex Cloud',['audio','dialog'],'https://ai.api.cloud.yandex.net/v1','yandexgpt-5.1','API-ключ','SpeechKit v3: асинхронные WAV PCM16, MP3, OGG/Opus до 24 МБ. ID удалённой задачи сохраняется. Анализ: AI Studio.'],
 ['openai','OpenAI',['audio','dialog'],'https://api.openai.com/v1','gpt-4o-mini-transcribe','API-ключ','Распознавание файла и анализ текста. Формат ответа зависит от выбранной модели.'],
 ['anthropic','Anthropic Claude',['dialog'],'https://api.anthropic.com/v1','claude-sonnet-5-5','API-ключ','Анализ расшифровки через Messages API.'],
 ['gemini','Google Gemini',['dialog'],'https://generativelanguage.googleapis.com/v1beta','gemini-4-neon','API-ключ','Анализ расшифровки и структурированный ответ.'],
 ['gigachat','Сбер GigaChat',['dialog'],'https://gigachat.devices.sberbank.ru/api/v1','GigaChat','Access token','Authorization key с получением access token автоматически, либо готовый access token.'],
 ['salute','Сбер SaluteSpeech',['audio'],'https://smartspeech.sber.ru/rest/v1','general','Access token','Синхронно: до одной минуты и 2 МБ. Authorization key с автоматическим получением access token.'],
 ['mistral','Mistral / Voxtral',['audio','dialog'],'https://api.mistral.ai/v1','voxtral-mini-latest','API-ключ','Voxtral — распознавание, Mistral — анализ. Выберите соответствующую модель.'],
 ['deepseek','DeepSeek',['dialog'],'https://api.deepseek.com','deepseek-chat','API-ключ','Анализ расшифровки через совместимый Chat Completions API.'],
 ['qwen','Alibaba Qwen',['dialog'],'https://dashscope-intl.aliyuncs.com/compatible-mode/v1','qwen-plus','API-ключ','Выберите модель и регион своего аккаунта Model Studio.'],
 ['deepgram','Deepgram',['audio'],'https://api.deepgram.com/v1','nova-3','API-ключ','Распознавание записей с русским языком.'],
 ['assembly','AssemblyAI',['audio'],'https://api.assemblyai.com/v2','universal-2','API-ключ','Загрузка и ожидание результата до пяти минут.'],
 ['google','Google Cloud Speech',['audio'],'https://speech.googleapis.com/v1','default','API-ключ','Синхронно: до одной минуты и 10 МБ; WAV/FLAC с корректными заголовками.'],
 ['azure','Microsoft Azure Speech',['audio'],'https://YOUR-REGION.api.cognitive.microsoft.com','default','Ключ ресурса','Fast transcription API. Укажите адрес вашего ресурса Speech.'],
 ['local','Локальный сервер',['audio','dialog'],'http://127.0.0.1:8080/v1','gigaam-v3-e2e-rnnt','Ключ, если нужен','Сервер распознавания: совместимый audio/transcriptions. Название модели и адрес задаются по настройкам сервера. Само приложение модели не запускает.'],
 ['compatible','Совместимый сервер',['audio','dialog'],'https://your-server.example/v1','model-id','API-ключ','Отдельно проверяются Chat Completions и multipart audio/transcriptions.']
 ];
 let pool=[],jobs=[],sequence=0,editing=null,detail=null,bucket='',filterBar=null,listPage=1,filteredIds=[],allJobIds=[];const durationPending=new Set();const selectedJobIds=new Set();const listPageSize=50;
 const pending=new Map();
 const request=(action,payload={})=>{
  if(!native)return Promise.reject(new Error('Эта операция доступна в Windows-приложении.'));
  return new Promise((resolve,reject)=>{const id='connect-'+(++sequence);pending.set(id,{resolve,reject,timer:0});arm(id);window.chrome.webview.postMessage({id,action,...payload});});
 };
 const arm=id=>{const waiter=pending.get(id);if(!waiter)return;clearTimeout(waiter.timer);waiter.timer=setTimeout(()=>{if(!pending.has(id))return;pending.delete(id);waiter.reject(new Error('Время ожидания истекло. Проверьте состояние перед повторным платным запросом.'));},660000);};
 if(native)window.chrome.webview.addEventListener('message',e=>{if(e.data.event==='jobs.import'){const status=document.getElementById('native-job-status');if(status&&e.data.message)status.textContent=e.data.message;if(e.data.id)arm(e.data.id);return;}if(e.data.event==='jobs.changed'){clearTimeout(listTimer);listTimer=setTimeout(()=>loadJobs().catch(()=>{}),250);return;}const p=pending.get(e.data.id);if(!p)return;clearTimeout(p.timer);pending.delete(e.data.id);e.data.error?p.reject(new Error(e.data.error)):p.resolve(e.data.result);});
 const node=(tag,text,cls)=>{const el=document.createElement(tag);if(text!==undefined)el.textContent=text;if(cls)el.className=cls;return el;};
 const button=(text,fn,cls)=>{const b=node('button',text,cls||'page-action');b.type='button';b.onclick=fn;return b;};
 const notice=node('p','','connection-notice');notice.role='status';const toast=node('div','','app-toast');toast.role='status';toast.hidden=true;document.body.append(toast);let toastTimer;
 function notify(text,error=false){notice.textContent=text;notice.dataset.error=String(error);toast.textContent=text;toast.dataset.error=String(error);toast.hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>toast.hidden=true,error?12000:6000);}
 async function work(action,payload={},b){if(b)b.disabled=true;try{const result=await request(action,payload);notify(result.message||'Готово');return result;}catch(e){notify(e.message,true);throw e;}finally{if(b)b.disabled=false;}}
 const settings=document.querySelector('[data-screen=settings]');
 settings.querySelector('.model-catalog').hidden=true;
 settings.querySelector('.credential-section').hidden=true;
 const area=node('div',undefined,'connection-manager');
 area.innerHTML='<div class="connection-intro"><h2>Подключения для обработки</h2><p class="note">Распознавание и анализ выбираются независимо. Для обработки доступны только проверенные и разрешённые подключения.</p></div><div class="active-connections"><label>Распознавание аудио<select id="active-audio"></select></label><label>Анализ диалога<select id="active-dialog"></select></label></div><div class="connection-toolbar"><h2>Мои подключения</h2><button type="button" class="solid" id="new-connection">Добавить подключение</button></div><div id="saved-connections"></div>';
 settings.append(area,notice);
 const dialog=document.createElement('dialog');dialog.id='connection-dialog';dialog.setAttribute('aria-labelledby','connection-title');
 dialog.innerHTML='<form id="connection-editor"><div class="connection-dialog-top"><h2 id="connection-title">Новое подключение</h2><button type="button" id="close-connection" aria-label="Закрыть">×</button></div><div class="connection-form-grid"><label>Провайдер<select name="provider"></select></label><label>Назначение<select name="kind"></select></label><label>Название<input name="name" required maxlength="120"></label><label>Модель<input name="model" list="model-suggestions" required placeholder="Точный идентификатор модели"></label><label class="wide">Адрес API<input name="endpoint" required type="url"></label><label><span id="folder-label">ID каталога / проекта</span><input name="folder" autocomplete="off"></label><label>Авторизация<select name="auth"><option value="bearer">API-ключ / access token</option><option value="oauth">Сбер Authorization key (OAuth)</option></select></label><label><span id="secret-label">Ключ</span><input name="secret" type="password" autocomplete="new-password" placeholder="Не изменять сохранённый ключ"></label><label>Тайм-аут, секунд<input name="timeout" type="number" min="15" max="600" value="120" required></label></div><p id="provider-help" class="note"></p><label class="connection-check"><input name="speakerLabeling" type="checkbox">SpeechKit v3: разделение двух голосов в смешанной моно записи (не определяет роли)</label><label class="connection-check"><input name="idAnalysis" type="checkbox">Строгий анализ по ID реплик (сервер с поддержкой JSON Schema)</label><label class="connection-check"><input name="textRoles" type="checkbox">Сначала предложить роли по тексту (два запроса API, роли предварительные)</label><label class="connection-check"><input name="enabled" type="checkbox" checked>Подключение включено</label><label class="connection-check"><input name="approved" type="checkbox">Этот адрес и провайдер разрешены для выбранных данных</label><p class="note">Сохранение не отправляет записи. Проверка анализа использует синтетический диалог; проверка аудио отправляет выбранный учебный файл и может тарифицироваться.</p><p id="connection-error" role="alert"></p><div class="form-actions"><button type="button" id="cancel-connection">Отмена</button><button type="button" id="import-connection-key">Импорт ключа</button><button type="submit" class="solid">Сохранить</button></div></form>';
 document.body.append(dialog);
 const suggestions=document.createElement('datalist');suggestions.id='model-suggestions';dialog.append(suggestions);
 const modelSuggestions={yandex:['general','deferred-general','yandexgpt-5.1','aliceai-llm','aliceai-llm-flash','deepseek-v4.1-flash','qwen3.6-35b-a3b'],openai:['gpt-4o-mini-transcribe','gpt-4o-transcribe','gpt-4o-transcribe-diarize','whisper-1','gpt-6.2-sol'],anthropic:['claude-sonnet-5-5','claude-haiku-5-5','claude-opus-5-5'],gemini:['gemini-4-neon','gemini-4-carbon'],gigachat:['GigaChat','GigaChat-Pro','GigaChat-Max'],mistral:['voxtral-mini-latest','mistral-small-latest','mistral-large-latest'],deepseek:['deepseek-chat','deepseek-reasoner'],qwen:['qwen-plus','qwen-max','qwen-turbo'],deepgram:['nova-3'],assembly:['universal-2','assemblyai-stt-3-7'],local:['whisper-large-v3','parakeet-tdt-0.6b-v3','Qwen3-8B']};
 const form=dialog.querySelector('form'),fields=form.elements;
 catalogue.forEach(p=>fields.provider.add(new Option(p[1],p[0])));
 function presets(reset){
  const p=catalogue.find(p=>p[0]===fields.provider.value);suggestions.replaceChildren(...(modelSuggestions[p[0]]||[]).map(value=>new Option(value,value)));
  const previous=fields.kind.value;fields.kind.replaceChildren(...p[2].map(kind=>new Option(kind==='audio'?'Распознавание аудио':'Анализ диалога',kind)));if(p[2].includes(previous))fields.kind.value=previous;
  if(reset){fields.name.value=p[1];fields.model.value=p[4];fields.endpoint.value=p[3];}
  if(fields.provider.value==='yandex'&&fields.kind.value==='audio'){if(reset)fields.endpoint.value='https://stt.api.cloud.yandex.net/stt/v3';if(reset)fields.model.value='general';}
  document.getElementById('secret-label').textContent=p[5];const sber=['gigachat','salute'].includes(fields.provider.value);fields.auth.options[1].disabled=!sber;if(reset)fields.auth.value=sber?'oauth':'bearer';document.getElementById('folder-label').textContent=sber?'Область доступа (scope)':'ID каталога / проекта';if(reset)fields.folder.value=sber?(fields.provider.value==='gigachat'?'GIGACHAT_API_PERS':'SALUTE_SPEECH_PERS'):'';document.getElementById('provider-help').textContent=p[6];fields.speakerLabeling.closest('label').hidden=fields.provider.value!=='yandex'||fields.kind.value!=='audio';if(reset)fields.speakerLabeling.checked=false;
 }
 function openEditor(connection){
  editing=connection;form.reset();fields.provider.value=connection?.provider||'yandex';presets(true);
  if(connection){for(const key of ['name','kind','model','endpoint','folder','timeout','auth'])fields[key].value=connection[key];fields.speakerLabeling.checked=!!connection.speakerLabeling;fields.idAnalysis.checked=!!connection.idAnalysis;fields.textRoles.checked=!!connection.textRoles;fields.enabled.checked=connection.enabled;fields.approved.checked=connection.approved;}
  fields.speakerLabeling.closest('label').hidden=fields.provider.value!=='yandex'||fields.kind.value!=='audio';
  fields.secret.value='';document.getElementById('connection-title').textContent=connection?'Изменить подключение':'Новое подключение';document.getElementById('connection-error').textContent='';dialog.showModal();
 }
 fields.provider.onchange=()=>{fields.secret.value="";presets(true);};
 fields.kind.onchange=()=>{const kind=fields.kind.value;presets(true);fields.kind.value=kind;if(fields.provider.value==='openai'&&kind==='dialog')fields.model.value='gpt-6.2-sol';if(fields.provider.value==='yandex'&&kind==='dialog'){fields.model.value='yandexgpt-5.1';fields.endpoint.value='https://ai.api.cloud.yandex.net/v1';}if(fields.provider.value==='mistral'&&kind==='dialog')fields.model.value='mistral-large-latest';};
 fields.textRoles.onchange=()=>{if(fields.textRoles.checked)fields.idAnalysis.checked=true;};
 document.getElementById('new-connection').onclick=()=>openEditor(null);
 document.getElementById('close-connection').onclick=()=>dialog.close();document.getElementById('cancel-connection').onclick=()=>dialog.close();
 async function saveConnection(importKey=false){const submit=form.querySelector('[type=submit]');submit.disabled=true;const connection={id:editing?.id||'',name:fields.name.value.trim(),provider:fields.provider.value,kind:fields.kind.value,endpoint:fields.endpoint.value.trim(),model:fields.model.value.trim(),folder:fields.folder.value.trim(),secret:fields.secret.value,approved:fields.approved.checked,enabled:fields.enabled.checked,verified:false,timeout:Number(fields.timeout.value),auth:fields.auth.value,speakerLabeling:fields.speakerLabeling.checked,idAnalysis:fields.idAnalysis.checked,textRoles:fields.textRoles.checked};fields.secret.value='';try{const result=await work(importKey?'connections.import':'connections.save',{connection});if(!result.cancelled){dialog.close();await refresh();}}catch(e){document.getElementById('connection-error').textContent=e.message;}finally{submit.disabled=false;}}
 form.onsubmit=e=>{e.preventDefault();saveConnection(false);};
 document.getElementById('import-connection-key').onclick=()=>{if(form.reportValidity())saveConnection(true);};
 function selects(){
  for(const kind of ['audio','dialog']){
   const select=document.getElementById('active-'+kind),previous=select.value||localStorage.getItem('sky-active-'+kind)||'';
   select.replaceChildren(new Option('Выберите проверенное подключение',''));
   pool.filter(c=>c.kind===kind).forEach(c=>{const option=new Option(c.name+' · '+c.model,c.id);option.disabled=!c.enabled||!c.verified||!c.approved;select.add(option);});
   if([...select.options].some(o=>o.value===previous&&!o.disabled))select.value=previous;
   select.onchange=()=>localStorage.setItem('sky-active-'+kind,select.value);
  }
 }
 async function refresh(){
  pool=native?await request('connections.list'):[];selects();
  const list=document.getElementById('saved-connections');list.replaceChildren();
  if(!pool.length){list.append(node('p','Подключений пока нет. Добавьте провайдера, укажите модель и выполните пробную проверку.','empty-description'));return;}
  pool.forEach(c=>{
   const row=node('article',undefined,'saved-connection'),info=node('div');
   info.append(node('h3',c.name),node('p',(c.kind==='audio'?'Распознавание':'Анализ')+' · '+c.model,'note'));
   const state=node('span',!c.enabled?'Отключено':!c.approved?'Не разрешено':c.verified?'Проверено':'Нужна проверка','connection-badge');state.dataset.ready=String(c.enabled&&c.approved&&c.verified);
   const actions=node('div',undefined,'connection-row-actions');
   actions.append(button('Настроить',()=>openEditor(c)),button(c.kind==='audio'?'Проверить на файле':'Проверить',async e=>{try{const result=await work(c.kind==='audio'?'connections.testAudio':'connections.check',{connectionId:c.id},e.currentTarget);await refresh();if(result.jobId){show('calls');await loadJobs();const job=jobs.find(item=>item.id===result.jobId);if(job)openJob(job);}}catch{}}),button('Удалить',()=>{const confirmDialog=document.createElement('dialog');const title=node('h2','Удалить подключение?');const text=node('p',c.name+' будет удалено вместе с ключом. История звонков сохраняется.');const actions=node('div',undefined,'form-actions');actions.append(button('Отмена',()=>confirmDialog.close()),button('Удалить',async()=>{try{await work('connections.delete',{connectionId:c.id});confirmDialog.close();await refresh();}catch{}},'solid'));confirmDialog.append(title,text,actions);document.body.append(confirmDialog);confirmDialog.addEventListener('close',()=>confirmDialog.remove());confirmDialog.showModal();}));
   if(c.kind==='dialog')actions.append(button('Список моделей',async e=>{try{const result=await work('connections.models',{connectionId:c.id},e.currentTarget);const chooser=document.createElement('dialog');chooser.className='model-chooser';chooser.append(node('h2','Модели аккаунта'),node('p','Выбор модели сбросит результат проверки подключения.','note'));result.models.forEach(model=>chooser.append(button(model,async()=>{try{await work('connections.save',{connection:{...c,model,secret:''}});chooser.close();await refresh();}catch{}})));chooser.append(button('Закрыть',()=>chooser.close()));chooser.addEventListener('close',()=>chooser.remove());document.body.append(chooser);chooser.showModal();}catch{}}));
   row.append(info,state,actions);list.append(row);
  });
 }
 // Separate persistent native processing from the educational browser demonstration.
 const importScreen=document.querySelector('[data-screen=import]');
 const realImport=node('div',undefined,'native-import');
 realImport.innerHTML='<h2>Обработка записей</h2><p class="note">Оригиналы, очередь и результаты сохраняются на этом компьютере. После выбора файлов начнётся отправка выбранным провайдерам.</p><form id="native-job-form"><label>Оператор<select name="person" required><option value="">Добавьте оператора в разделе «Данные»</option></select></label><label>Дата и время звонка, если известны<input name="callDate" type="datetime-local"></label><label>Внешний номер звонка, если есть<input name="externalId" maxlength="80" placeholder="Номер из телефонии"></label><label>Основание и источник записей<input name="basis" required placeholder="Учебные записи / ссылка на утверждённое основание"></label><label>Версия мягкого регламента<select name="regulation" required><option value="">Импортируйте регламент в разделе «Данные»</option></select></label><p class="note" id="selected-connections-caption"></p><button class="solid native-start" type="submit">Начать обработку</button><button type="button" class="page-action" id="go-connections">Настроить подключения</button></form><p id="native-job-status" role="status"></p>';
 if(native){const badge=importScreen.querySelector('.pill');if(badge)badge.textContent='Локальная очередь';const hint=importScreen.querySelector(':scope>.note');if(hint)hint.textContent='Выберите проверенные подключения в настройках и загрузите учебные записи.';document.getElementById('import-draft').hidden=true;document.getElementById('import-progress').hidden=true;importScreen.append(realImport);}
 const jobForm=realImport.querySelector('form');
 let directoryData={centers:[],operators:[]};
 async function loadDirectory(){
  directoryData=await request('directory.list');
  const selected=jobForm.elements.person.value||localStorage.getItem('sky-native-operator')||'';
  const select=jobForm.elements.person;select.replaceChildren(new Option('Выберите оператора',''));
  directoryData.centers.filter(c=>!c.archived).forEach(center=>{const group=document.createElement('optgroup');group.label=center.name;directoryData.operators.filter(o=>o.centerId===center.id&&!o.archived).forEach(o=>group.append(new Option(o.name,o.id)));select.append(group);});
  if([...select.options].some(o=>o.value===selected))select.value=selected;
  select.onchange=()=>localStorage.setItem('sky-native-operator',select.value);
  const list=document.getElementById('native-centers');if(!list)return;list.replaceChildren();
  if(!directoryData.centers.length){list.append(node('p','Добавьте колл-центр, затем операторов. Они появятся в выборе при импорте звонков.','empty-description'));
   let legacy=[];try{legacy=JSON.parse(localStorage.getItem('sky-centers')||'[]');}catch{}
   if(Array.isArray(legacy)&&legacy.length)list.append(button('Перенести колл-центры из предыдущего макета',async()=>{try{await work('directory.importLegacy',{centers:legacy});await loadDirectory();}catch{}}));
   return;}
  directoryData.centers.forEach(center=>{
   const article=node('article',undefined,'directory-center');article.append(node('h3',center.name+(center.archived?' · Архив':'')),node('p',center.address,'note'));
   const actions=node('div',undefined,'connection-row-actions');
   if(!center.archived){actions.append(button('Изменить',()=>editDirectory('center',center)),button('Добавить оператора',()=>editDirectory('operator',{centerId:center.id})),button('Архивировать',async()=>{try{await work('directory.archive',{entityId:center.id,center:true});await loadDirectory();}catch{}}));}
   if(center.archived)actions.append(button('Восстановить',async()=>{try{await work('directory.archive',{entityId:center.id,center:true,archived:false});await loadDirectory();}catch{}}));
   article.append(actions);
   directoryData.operators.filter(o=>o.centerId===center.id).forEach(operator=>{const row=node('div',undefined,'directory-operator');row.append(node('span',operator.name+(operator.archived?' · Архив':'')));if(!center.archived&&!operator.archived)row.append(button('Изменить',()=>editDirectory('operator',operator)),button('В архив',async()=>{try{await work('directory.archive',{entityId:operator.id,center:false});await loadDirectory();}catch{}}));if(!center.archived&&operator.archived)row.append(button('Восстановить',async()=>{try{await work('directory.archive',{entityId:operator.id,center:false,archived:false});await loadDirectory();}catch{}}));article.append(row);});
   list.append(article);
  });
 }
 function editDirectory(kind,value={}){
  const modal=document.createElement('dialog');modal.className='directory-editor';
  const form=node('form');form.innerHTML='<h2></h2><label>Название / ФИО<input name="name" required maxlength="180"></label>'+(kind==='center'?'<label>Адрес<input name="address" required maxlength="240"></label>':'<label>Колл-центр<select name="center" required></select></label>')+'<p role="alert" class="directory-error"></p><div class="form-actions"><button type="button" class="page-action">Отмена</button><button type="submit" class="solid">Сохранить</button></div>';
  form.querySelector('h2').textContent=(value.id?'Изменить ':'Добавить ')+(kind==='center'?'колл-центр':'оператора');
  form.elements.name.value=value.name||'';
  if(kind==='center'){form.elements.name.maxLength=120;form.elements.address.value=value.address||'';}
  else{directoryData.centers.filter(c=>!c.archived).forEach(c=>form.elements.center.add(new Option(c.name,c.id)));form.elements.center.value=value.centerId||directoryData.centers.find(c=>!c.archived)?.id||'';}
  form.querySelector('[type=button]').onclick=()=>modal.close();
  form.onsubmit=async e=>{e.preventDefault();const b=form.querySelector('[type=submit]');try{await work(kind==='center'?'directory.center':'directory.operator',kind==='center'?{centerId:value.id||'',name:form.elements.name.value,address:form.elements.address.value}:{operatorId:value.id||'',centerId:form.elements.center.value,name:form.elements.name.value},b);modal.close();await loadDirectory();}catch(e){form.querySelector('.directory-error').textContent=e.message;}};
  modal.append(form);document.body.append(modal);modal.addEventListener('close',()=>modal.remove());modal.showModal();
 }
 if(native){
  const storageSide=document.querySelector('[data-side=storage]');if(storageSide)storageSide.replaceChildren(node('h2','Справочники'),node('p','Колл-центры, операторы и версии регламентов сохраняются на этом компьютере.','note'));
  const column=document.querySelector('.center-column'),heading=column.querySelector('.bar');
  column.replaceChildren(heading,button('Добавить колл-центр',()=>editDirectory('center'),'page-action'));
  const list=node('div');list.id='native-centers';column.append(list);
  loadDirectory().catch(e=>notify(e.message,true));
 }

 let regulationPool=[];
 async function loadRegulations(){
  regulationPool=await request('regulations.list');
  const previous=jobForm.elements.regulation.value||localStorage.getItem('sky-native-regulation')||'';
  jobForm.elements.regulation.replaceChildren(new Option('Выберите сохранённый регламент',''));
  regulationPool.filter(r=>!r.archived).forEach(r=>jobForm.elements.regulation.add(new Option(r.name+' · версия '+r.version,r.id)));
  if(regulationPool.some(r=>r.id===previous&&!r.archived))jobForm.elements.regulation.value=previous;
  jobForm.elements.regulation.onchange=()=>localStorage.setItem('sky-native-regulation',jobForm.elements.regulation.value);
  const list=document.getElementById('native-regulations');if(!list)return;list.replaceChildren();
  if(!regulationPool.length)list.append(node('p','Импортируйте первый регламент. После извлечения текста он сразу появится в выборе для обработки.','empty-description'));
  regulationPool.forEach(r=>{
    const row=node('article',undefined,'saved-connection'),info=node('div');info.append(node('h3',r.name+' · версия '+r.version),node('p',new Date(r.created).toLocaleString('ru-RU')+(r.archived?' · В архиве':''),'note'));
    info.append(node('p','Период: '+(r.effectiveFrom||'не задан')+' — '+(r.effectiveUntil||'не задан'),'note'));
    const actions=node('div',undefined,'connection-row-actions');
    actions.append(button('Посмотреть текст',()=>{
     const preview=document.createElement('dialog');preview.className='regulation-text-preview';
     preview.append(node('h2',r.name+' · версия '+r.version),node('p','SHA-256: '+r.hash,'note'));
     let blocks=[];try{blocks=JSON.parse(r.blocks||'[]');}catch{}
     if(Array.isArray(blocks))blocks.forEach(block=>{const marker=block.kind==='page'?'[страница '+block.number+']':'[абзац '+block.number+']';const item=node('article',undefined,'regulation-block');item.append(node('p',marker+' · '+block.id,'note'),node('pre',block.text||'','transcript-text'));preview.append(item);});
     preview.append(node('h3','Текст для анализа'),node('pre',r.text,'transcript-text'),button('Закрыть',()=>preview.close()));
     document.body.append(preview);preview.addEventListener('close',()=>preview.remove());preview.showModal();
    }));
    if(!r.archived)actions.append(button('Архивировать',async()=>{try{await work('regulations.archive',{regulationId:r.id});await loadRegulations();}catch{}}));
    row.append(info,actions);list.append(row);
  });
 }
 if(native){
  const library=document.querySelector('.regulation-library');
  const heading=library.querySelector('.illustrated-heading');
  library.replaceChildren(heading,node('p','Локальный импорт TXT, DOCX и PDF с текстовым слоем. До 10 МБ, 200 страниц PDF и 200 000 символов. OCR не выполняется.','note'));
  const form=node('form',undefined,'native-regulation-form');form.innerHTML='<label>Название регламента<input name="title" placeholder="По умолчанию — имя файла"></label><label>Действует с<input name="effectiveFrom" type="date"></label><label>Действует по<input name="effectiveUntil" type="date"></label><label>Кодировка TXT<select name="encoding"><option value="utf-8">UTF-8</option><option value="windows-1251">Windows-1251</option></select></label><button type="submit" class="page-action">Импортировать документ</button>';
  const list=node('div');list.id='native-regulations';library.append(form,list);
  form.onsubmit=async e=>{e.preventDefault();const b=form.querySelector('button');try{await work('regulations.import',{name:form.elements.title.value,encoding:form.elements.encoding.value,effectiveFrom:form.elements.effectiveFrom.value,effectiveUntil:form.elements.effectiveUntil.value},b);await loadRegulations();}catch{}};
  loadRegulations().catch(e=>notify(e.message,true));
  const references=node('section',undefined,'reference-library');references.append(node('h2','Справочные значения'),node('p','Отдельные условия, цены и источники с датами действия. Новая запись создаёт неизменяемую версию. Пересекающиеся активные версии требуют уточнения перед анализом.','note'));
  const factForm=node('form',undefined,'reference-form');factForm.innerHTML='<label>Условие / ключ<input name="key" required maxlength="240" placeholder="Тариф X / абонентская плата"></label><label>Правильное значение<input name="value" required maxlength="2000"></label><label>Единица измерения<input name="unit" maxlength="120"></label><label>Источник значения<textarea name="source" required maxlength="10000"></textarea></label><label>Действует с<input name="effectiveFrom" type="date" required></label><label>Действует по<input name="effectiveUntil" type="date"></label><button type="submit" class="solid">Добавить версию значения</button>';
  const factsList=node('div');references.append(factForm,factsList);document.querySelector('[data-screen=storage]').append(references);
  async function loadReferences(){const facts=await request('references.list');factsList.replaceChildren();let page=0;function render(){factsList.replaceChildren();for(const fact of facts.slice(page*50,page*50+50)){const row=node('article',undefined,'saved-connection');row.append(node('h3',fact.key+' · версия '+fact.version),node('p',fact.value+' '+fact.unit),node('p',fact.source,'note'),node('p',fact.effectiveFrom+' — '+(fact.effectiveUntil||'без окончания')+(fact.archived?' · В архиве':''),'note'));if(!fact.archived)row.append(button('Архивировать версию',async()=>{try{await work('references.archive',{factId:fact.id});await loadReferences();}catch{}}));factsList.append(row);}if(facts.length>50){const back=button('Назад',()=>{page--;render();}),next=button('Далее',()=>{page++;render();});back.disabled=page===0;next.disabled=(page+1)*50>=facts.length;factsList.append(back,node('span',(page+1)+' / '+Math.ceil(facts.length/50)),next);}}render();}
  factForm.onsubmit=async e=>{e.preventDefault();const payload={};for(const name of ['key','value','unit','source','effectiveFrom','effectiveUntil'])payload[name]=factForm.elements[name].value;try{await work('references.add',payload,factForm.querySelector('button'));factForm.reset();await loadReferences();}catch{}};
  loadReferences().catch(e=>notify(e.message,true));

  const activity=node('section',undefined,'activity-journal');
  activity.append(node('h2','Журнал действий'),node('p','Просмотр, выгрузки, изменения справочников и подключений. События подключений хранятся с настройками. Журнал доступен только для чтения в интерфейсе; его защита зависит от прав Windows.','note'));
  const activityList=node('div');activityList.id='activity-log';activity.append(activityList);
  document.querySelector('[data-screen=storage]').append(activity);
  loadActivity().catch(e=>notify(e.message,true));
 }
 async function loadActivity(){
  const host=document.getElementById('activity-log');if(!host)return;
  const [actions,connections]=await Promise.all([request('jobs.activity'),request('connections.audit')]);
  const labels={'connections.save':'Сохранение подключения','connections.import':'Импорт ключа подключения','connections.delete':'Удаление подключения','connections.check':'Проверка подключения анализа','connections.testAudio':'Проверка подключения распознавания'};
  const rows=[...(Array.isArray(actions)?actions:[]),...(Array.isArray(connections)?connections:[]).map(item=>({...item,action:labels[item.action]||item.action,jobId:item.connectionId}))].sort((a,b)=>String(b.created).localeCompare(String(a.created)));host.replaceChildren();
  if(!rows.length){host.append(node('p','Записей журнала пока нет.','empty-description'));return;}
  rows.forEach(item=>{const row=node('article',undefined,'structured-row');const parts=[new Date(item.created).toLocaleString('ru-RU'),item.actor,item.action];if(item.jobId)parts.push(item.jobId);row.append(node('p',parts.join(' · ')));host.append(row);});
 }

 document.getElementById('go-connections')?.addEventListener('click',()=>show('settings'));
 jobForm.onsubmit=async e=>{e.preventDefault();const b=jobForm.querySelector('[type=submit]');const status=document.getElementById('native-job-status');b.disabled=true;try{const result=await request('jobs.submit',{audio:document.getElementById('active-audio').value,dialog:document.getElementById('active-dialog').value,operatorId:jobForm.elements.person.value,basis:jobForm.elements.basis.value,callDate:jobForm.elements.callDate.value,regulationId:jobForm.elements.regulation.value,externalId:jobForm.elements.externalId.value});status.textContent=result.cancelled?'Выбор файлов отменён.':result.message;await loadJobs();}catch(e){status.textContent=e.message;}finally{b.disabled=false;}};
 const detailPanel=node('article',undefined,'native-call-detail');detailPanel.hidden=true;document.querySelector('[data-screen=calls]').append(detailPanel);
 const stateNames={queued:'В очереди',transcribing:'Распознавание',analyzing:'Анализ',ready:'Готово к проверке',error:'Ошибка',interrupted:'Прервано',cancelled:'Отменено','needs-analysis':'Нужен повторный анализ'};

 function markSpeakers(job){
  const original=job.originalTranscript||job.transcript,lines=original.replaceAll(String.fromCharCode(13),'').split(String.fromCharCode(10));
  let roles={};try{roles=JSON.parse(job.transcriptReview||'{}').roles||{};}catch{}
  const modal=document.createElement('dialog');modal.className='speaker-editor';
  modal.innerHTML='<h2>Участники разговора</h2><p class="note">Назначайте роли после прослушивания аудио. Текст реплик не редактируется. Сохранение создаёт новую версию; исходная расшифровка и прошлый анализ остаются в истории.</p><div class="speaker-lines"></div><div class="speaker-pagination"></div><form><label>Основание разметки<textarea name="reason" required rows="2" placeholder="Как установлено авторство реплик"></textarea></label><p class="speaker-error" role="alert"></p><div class="form-actions"><button type="button" class="page-action">Отмена</button><button type="submit" class="solid">Сохранить новую версию</button></div></form>';
  const previewAudio=document.createElement('audio');previewAudio.controls=true;previewAudio.className='call-audio';previewAudio.src='https://audio.skyinsight.example/'+encodeURIComponent(job.file);modal.querySelector('h2').after(previewAudio);document.querySelector('.native-call-detail audio')?.pause();
  const host=modal.querySelector('.speaker-lines'),pagination=modal.querySelector('.speaker-pagination'),form=modal.querySelector('form');let page=0;
  function render(){
   host.replaceChildren();pagination.replaceChildren();
   lines.slice(page*50,page*50+50).forEach((line,offset)=>{const index=page*50+offset,row=node('div',undefined,'speaker-line'),text=node('p',String(index+1)+'. '+line),select=document.createElement('select');
    select.setAttribute('aria-label','Роль реплики '+(index+1));
    select.replaceChildren(new Option('Оставить исходную разметку',''),new Option('Оператор','оператор'),new Option('Клиент','клиент'),new Option('Не определён','не определён'));
    select.value=roles[index]||'';select.onchange=()=>{if(select.value)roles[index]=select.value;else delete roles[index];};
    const content=node('div');content.append(text);
    if(line.startsWith('[')&&line.includes(']')){const stamp=line.slice(1,line.indexOf(']')).split(':').map(Number);if((stamp.length===2||stamp.length===3)&&stamp.every(Number.isFinite)){const seconds=stamp.reduce((total,n)=>total*60+n,0);content.append(button('Прослушать фрагмент',()=>{previewAudio.currentTime=seconds;previewAudio.focus();},'evidence-link'));}}
    row.append(content,select);host.append(row);
   });
   const back=button('Назад',()=>{page--;render();}),next=button('Далее',()=>{page++;render();});back.disabled=page===0;next.disabled=(page+1)*50>=lines.length;
   pagination.append(back,node('span','Реплики '+(page*50+1)+'–'+Math.min(lines.length,(page+1)*50)+' из '+lines.length),next);
  }
  form.querySelector('[type=button]').onclick=()=>modal.close();
  form.onsubmit=async e=>{e.preventDefault();try{await work('jobs.markTranscript',{jobId:job.id,roles,reason:form.elements.reason.value},form.querySelector('[type=submit]'));modal.close();await loadJobs();}catch(e){modal.querySelector('.speaker-error').textContent=e.message;}};
  modal.addEventListener('close',()=>{previewAudio.pause();previewAudio.removeAttribute('src');previewAudio.load();modal.remove();});document.body.append(modal);render();modal.showModal();
 }
 function readJson(text){try{const value=JSON.parse(text||'{}');return value&&typeof value==='object'?value:{};}catch{return {};}}
 function effectiveConflict(job){const review=readJson(job.review);if(Object.prototype.hasOwnProperty.call(review,'conflict'))return review.conflict===true;return readJson(job.analysis).conflict===true;}
 function modelAssessment(result){const conflict=result.conflict===true?'конфликт':'без конфликта';if(result.outcome==='Клиент ушёл')return 'Оценка модели: ушёл, '+conflict;return 'Оценка модели: '+(result.outcome||'Недостаточно данных')+', '+conflict;}
 function jobDay(job){const match=/^(\d{4}-\d{2}-\d{2})/.exec(String(job.callDate||job.created||''));return match?match[1]:'';}
 function jobWhen(job){const match=/^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2}))?/.exec(String(job.callDate||job.created||''));if(!match)return '—';return match[4]?match[3]+'.'+match[2]+'.'+match[1]+', '+match[4]+':'+match[5]:match[3]+'.'+match[2]+'.'+match[1];}
 function jobTopic(job){const topic=readJson(job.analysis).topic;return typeof topic==='string'?topic:'';}
 function listOutcome(job){const review=readJson(job.review);if(typeof review.outcome==='string'&&review.outcome)return review.outcome;const analysis=readJson(job.analysis);return typeof analysis.outcome==='string'&&analysis.outcome?analysis.outcome:'Не определён';}
 function coverageOf(result){
  const stored=result&&result.coverage;
  if(stored&&[stored.assessed,stored.unverifiable,stored.notApplicable,stored.requiresReview].every(value=>Number.isFinite(value)))return stored;
  const checks=Array.isArray(result?.checks)?result.checks.filter(check=>!check?.requirementType||check.requirementType==='обязательное'):[];
  if(!checks.length)return null;
  const status=check=>check.completeness||check.status||'';
  return {assessed:checks.filter(check=>status(check)&&!['недостаточно данных','не применимо','требует проверки'].includes(status(check))).length,unverifiable:checks.filter(check=>status(check)==='недостаточно данных').length,notApplicable:checks.filter(check=>status(check)==='не применимо').length,requiresReview:checks.filter(check=>status(check)==='требует проверки').length};
 }
 function hasViolation(job){const checks=readJson(job.analysis).checks;const manual=readJson(job.review).checks||{};return Array.isArray(checks)&&checks.some(check=>{if(!check||check.requirementType!=='обязательное')return false;const corrected=manual[check.id]&&manual[check.id].correctness;return (typeof corrected==='string'?corrected:check.correctness)==='обнаружено несоответствие';});}
 function cardStamp(job){return [job.state,job.transcript,job.analysis,job.review,job.error,job.title,job.person,job.callDate,job.externalId,JSON.stringify(job.recordingCoverage)].join('\u0001');}
 function reviewDraft(){const form=detailPanel.querySelector('form.call-review:not(.recording-coverage)');if(!form||!detail)return null;return {id:detail.id,outcome:form.elements.outcome.value,reason:form.elements.reason.value,wanted:form.dataset.conflictWanted==='1'};}
 async function openJob(job,options={}){
  if(!options.loaded){try{job=await request('jobs.get',{jobId:job.id});}catch(e){notify(e.message,true);return;}}
  detail=job;callDetail=true;document.querySelector('.call-journal').hidden=true;document.querySelectorAll('[data-call]').forEach(a=>a.hidden=true);document.querySelector('.call-back').hidden=true;detailPanel.replaceChildren();detailPanel.hidden=false;
  if(options.record)request('jobs.opened',{jobId:job.id}).catch(()=>{});
  detailPanel.append(button('← Все звонки',()=>{detail=null;callDetail=false;detailPanel.hidden=true;document.querySelector('.call-journal').hidden=false;}),node('h1',job.person),node('p',job.title+' · '+new Date(job.created).toLocaleString('ru-RU'),'note'),node('p',[job.centerName,job.centerAddress].filter(Boolean).join(' · '),'note'));
  let audio=null;if(job.file){audio=document.createElement('audio');audio.controls=true;audio.className='call-audio';audio.src='https://audio.skyinsight.example/'+encodeURIComponent(job.file);detailPanel.append(audio);}if(job.callDate)detailPanel.append(node('p','Дата звонка: '+new Date(job.callDate).toLocaleString('ru-RU'),'note'));if(job.externalId)detailPanel.append(node('p','Внешний номер: '+job.externalId,'note'));
  if(job.transcript&&!['queued','transcribing','analyzing'].includes(job.state))detailPanel.append(button('Разметить участников',()=>markSpeakers(job)));
  const facts=node('p',stateNames[job.state]+' · '+job.audio.name+' → '+job.dialog.name,'call-facts');detailPanel.append(facts);detailPanel.append(button('Сохранить PDF',async()=>{try{await work('jobs.pdf',{jobId:job.id});}catch{}}));
  if(job.error)detailPanel.append(node('p',job.error,'connection-notice'));
  const cols=node('div',undefined,'cols'),left=node('section'),right=node('section');left.append(node('h2','Расшифровка'),node('p',job.transcript||'Текст появится после распознавания.','transcript-text'));
  right.append(node('h2','Анализ ИИ'));

  if(job.analysis){try{
   const result=JSON.parse(job.analysis);if(result.textRoleMarkup?.parts){const roles=node('details',undefined,'text-role-proposals');roles.append(node('summary','Предварительные роли по тексту'),node('p','Это смысловая разметка нейросетью, а не подтверждённые голоса. Исходная расшифровка сохранена.','analysis-warning'));for(const part of result.textRoleMarkup.parts){const labels={operator:'Предположительно оператор',customer:'Предположительно клиент',unknown:'Роль не определена'};const row=node('div',undefined,'text-role-part');row.append(node('strong',(labels[part.roleSuggestion]||labels.unknown)+' · '+part.id),node('p',part.text),node('small',part.reason||''));roles.append(row);}left.append(roles);}if(result.wireVersion)right.append(node('p','Анализ по ID реплик. Неопределённое авторство и неподтверждённая полнота не считаются нарушениями.','analysis-warning'));
   const addEvidence=(host,items)=>{for(const item of Array.isArray(items)?items:typeof items==='string'?[{quote:items}]:[]){
    const quote=typeof item==='string'?item:item.quote;if(!quote)continue;
    const label=(item.utteranceId?item.utteranceId+' · ':'')+quote;
    if(Number.isFinite(item.startSeconds)&&audio){const at=item.startSeconds;const b=button(Math.floor(at/60)+':'+String(Math.floor(at%60)).padStart(2,'0')+' · '+label,()=>{audio.currentTime=at;audio.focus();},'evidence-link');host.append(b);}
    else host.append(node('p',label,'note'));
   }};
   right.append(node('h3',result.outcome),node('p',modelAssessment(result),'model-assessment'),node('p',result.summary||result.reason||''));
   addEvidence(right,result.outcomeEvidence);
   if(effectiveConflict(job)){right.append(node('strong','Уход к конкуренту'));addEvidence(right,result.conflictEvidence);}
   let segments=[];try{segments=JSON.parse(job.segments||'[]');}catch{}
   const defects=(Array.isArray(segments)?segments:[]).filter(item=>item&&String(item.defect||'').trim());
   if(defects.length){const note=node('div',undefined,'coverage-summary');note.append(node('strong','Технические замечания'),node('p','Эти интервалы не снижают оценку и не считаются нарушением.','note'));defects.forEach(item=>{const at=Number.isFinite(item.startSeconds)?Math.floor(item.startSeconds/60)+':'+String(Math.floor(item.startSeconds%60)).padStart(2,'0')+' · ':'';note.append(node('p',at+item.defect));});right.append(note);}
   const coverage=coverageOf(result);
   if(coverage){if(coverage.assessed===0)right.append(node('p','Оценка не сформирована: нет оценённых обязательных пунктов.','analysis-warning'));right.append(node('p','Оценено: '+coverage.assessed+' · Непроверяемых: '+coverage.unverifiable+' · Не применимо: '+coverage.notApplicable+' · Требует проверки: '+coverage.requiresReview,'coverage-summary'));}
   for(const warning of result.warnings||[])right.append(node('p',warning,'analysis-warning'));
   for(const check of result.checks||[]){
    const row=node('div',undefined,'line');row.append(node('strong',String(check.requirement||'')),node('p',(check.requirementType||'Требование')+' · Полнота: '+(check.completeness||check.status||'не проверено')),node('p','Корректность: '+(check.correctness||'не проверено'),'note'));
    if(check.statusCode){const labels={OBSERVED:'Действие найдено',POSSIBLE_MISMATCH:'Возможное несоответствие',NOT_APPLICABLE:'Не применимо',INSUFFICIENT_DATA:'Недостаточно данных',REVIEW_REQUIRED:'Требует проверки'};const badge=node('p',labels[check.statusCode]||'Требует проверки','id-analysis-status');badge.dataset.status=check.statusCode;row.append(badge);if(check.modelStatus==='POSSIBLE_MISMATCH')row.append(node('p','Модель предложила несоответствие. Это предварительный вывод, требующий проверки источника и авторства.','analysis-warning'));if(check.proposedExpectedValue)row.append(node('p','Эталон, предложенный моделью (проверьте источник): '+check.proposedExpectedValue,'note'));if(check.observedValue)row.append(node('p','В разговоре: '+check.observedValue,'note'));}
    if(check.sourceRanges?.length){const refs=node('details');refs.append(node('summary','Исходные фрагменты и роли'));for(const part of check.sourceRanges)refs.append(node('p',part.id+' · '+part.roleSuggestion+' (автоматически) · '+part.text,'note'));row.append(refs);}
    if(check.regulationQuote){const source=node('details');source.append(node('summary','Фрагмент регламента'),node('p',check.regulationQuote,'regulation-quote'));row.append(source);}
    if(check.explanation)row.append(node('p',check.explanation));
    if(check.correctValue)row.append(node('p','Правильное значение: '+check.correctValue,'note'));
    for(const source of check.regulationSources||[])row.append(node('p',(source.kind==='page'?'Страница ':source.kind==='paragraph'?'Абзац ':'Фрагмент ')+(source.number??source.offset)+' · '+source.id,'note'));
    if(check.referenceQuote)row.append(node('p','Источник: '+check.referenceQuote,'regulation-quote'));
    if(check.missingInformation)row.append(node('p','Недостающие сведения: '+check.missingInformation,'note'));
    if(check.checkedInterval)row.append(node('p','Проверенный интервал: '+check.checkedInterval.startSeconds+'–'+check.checkedInterval.endSeconds+' с','note'));
    addEvidence(row,check.evidence);
    let manual;try{manual=JSON.parse(job.review||'{}').checks?.[check.id];}catch{}
    if(manual)row.append(node('p','Решение руководителя: '+manual.completeness+' · '+manual.correctness,'manual-check-result'),node('p',manual.reason+' · '+manual.reviewer+' · '+new Date(manual.created).toLocaleString('ru-RU'),'note'));
    if(job.state==='ready'&&check.id)row.append(button('Исправить оценку',()=>{
     const modal=document.createElement('dialog');modal.className='connection-dialog check-review-dialog';modal.setAttribute('aria-label','Ручная оценка требования');
     const form=node('form',undefined,'call-review');form.append(node('h2','Проверка требования'),node('p',check.requirement),node('p','Оценка модели: '+(check.completeness||check.status)+' · '+check.correctness,'note'));
     const full=document.createElement('select'),correct=document.createElement('select');
     for(const value of ['выполнено полностью','выполнено частично','не выполнено','не применимо','недостаточно данных','требует проверки'])full.add(new Option(value,value));
     for(const value of ['соответствует справочнику','обнаружено несоответствие','несоответствие исправлено','не проверено','не применимо'])correct.add(new Option(value,value));
     full.value=manual?.completeness||check.completeness||check.status;correct.value=manual?.correctness||check.correctness;
     for(const [title,input] of [['Полнота',full],['Корректность',correct]]){const label=node('label',title);input.setAttribute('aria-label',title);label.append(input);form.append(label);}
     const reason=document.createElement('textarea');reason.required=true;reason.maxLength=10000;reason.rows=3;reason.value=manual?.reason||'';const label=node('label','Основание решения и подтверждающие реплики');label.append(reason);form.append(label);
     const save=button('Сохранить оценку',()=>{},'solid');save.type='submit';form.append(save,button('Отмена',()=>modal.close()));
     form.onsubmit=async e=>{e.preventDefault();save.disabled=true;try{await work('jobs.correctCheck',{jobId:job.id,checkId:check.id,completeness:full.value,correctness:correct.value,reason:reason.value});modal.close();await loadJobs();}catch{}finally{save.disabled=false;}};
     modal.append(form);modal.addEventListener('close',()=>modal.remove());document.body.append(modal);modal.showModal();
    },'quiet'));
    right.append(row);
   }
   right.append(node('p','Неопределённые пункты и рекомендации не считаются обязательными нарушениями.','note'));
  }catch{right.append(node('p','Ответ требует ручной проверки.'));}}

  else right.append(node('p','Результат появится после анализа.','note'));
  cols.append(left,right);detailPanel.append(cols);
  if(job.transcript&&!['queued','transcribing','analyzing'].includes(job.state)){
   const coverage=node('form',undefined,'call-review recording-coverage');
   coverage.append(node('h2','Полнота записи и расшифровки'),node('p','После прослушивания всей записи подтвердите её границы и сверку расшифровки. Изменение проверки требует повторного анализа.','note'));
   const complete=document.createElement('input');complete.type='checkbox';complete.checked=job.recordingCoverage?.recordingComplete===true;
   const fullText=document.createElement('input');fullText.type='checkbox';fullText.checked=job.recordingCoverage?.transcriptComplete===true;
   for(const [input,title] of [[complete,'Запись содержит весь разговор от начала до конца'],[fullText,'Расшифровка сверена с записью, пропусков и неразборчивых фрагментов нет']]){const label=node('label',title);label.append(input);coverage.append(label);}
   const reason=document.createElement('textarea');reason.required=true;reason.maxLength=10000;reason.value=job.recordingCoverage?.reason||'';
   const label=node('label','Основание проверки');label.append(reason);coverage.append(label);
   const save=button('Сохранить проверку полноты',()=>{},'solid');save.type='submit';coverage.append(save);
   coverage.onsubmit=async e=>{e.preventDefault();save.disabled=true;try{await work('jobs.coverage',{jobId:job.id,complete:complete.checked,transcriptComplete:fullText.checked,reason:reason.value});await loadJobs();}catch{}finally{save.disabled=false;}};
   detailPanel.append(coverage);
  }
  const evidence=node('details');evidence.append(node('summary','Параметры и основание обработки'),node('p',job.basis),node('p','Регламент: '+(job.regulationName||'')+' · версия '+(job.regulationVersion||'—')),node('p',job.regulation),node('p','Версия расшифровки: '+(job.transcriptVersion||1)),node('p','Модели: '+job.audio.model+' / '+job.dialog.model));detailPanel.append(evidence);
  
 if(job.state==='ready'){
  const review=node('form',undefined,'call-review');review.innerHTML='<h2>Решение руководителя</h2><p class="note">Сохраняется отдельно от исходного ответа модели.</p><label>Исход<select name="outcome"><option>Клиент согласился</option><option>Клиент ушёл</option><option>Требует проверки</option><option>Недостаточно данных</option></select></label><label class="call-filter-check">Уход к конкуренту<input name="conflict" type="checkbox"></label><p class="note">Признак ставится только вместе с исходом «Клиент ушёл», если клиент ушёл или собирается уйти к конкуренту. Другой отказ, пауза, недовольство и технический дефект звука признак не ставят. Основание — реплики разговора, не текст вводных фраз. Цитату из расшифровки возьмите в кавычки «».</p><label>Основание<textarea name="reason" rows="3" required placeholder="Цитата клиента в «кавычках» и что исправлено"></textarea></label><button class="solid" type="submit">Сохранить правку</button>';
  const model=readJson(job.analysis),saved=readJson(job.review);
  review.elements.outcome.value=saved.outcome||model.outcome||'Требует проверки';
  review.elements.reason.value=saved.reason||'';
  if(options.draft&&options.draft.id===job.id){review.elements.outcome.value=options.draft.outcome;review.elements.reason.value=options.draft.reason;review.dataset.conflictWanted=options.draft.wanted?'1':'0';}
  else review.dataset.conflictWanted=(Object.prototype.hasOwnProperty.call(saved,'conflict')?saved.conflict===true:model.conflict===true)?'1':'0';
  const syncConflict=()=>{const allowed=review.elements.outcome.value==='Клиент ушёл';review.elements.conflict.disabled=!allowed;review.elements.conflict.checked=allowed&&review.dataset.conflictWanted==='1';};
  review.elements.conflict.addEventListener('change',()=>{if(!review.elements.conflict.disabled)review.dataset.conflictWanted=review.elements.conflict.checked?'1':'0';});
  review.elements.outcome.addEventListener('change',syncConflict);syncConflict();
  review.onsubmit=async e=>{e.preventDefault();try{await work('jobs.correct',{jobId:job.id,outcome:review.elements.outcome.value,reason:review.elements.reason.value,conflict:review.elements.outcome.value==='Клиент ушёл'&&review.elements.conflict.checked});await loadJobs();}catch{}};detailPanel.append(review);
 }
 if(job.transcript&&job.state!=='queued'&&job.state!=='transcribing'&&job.state!=='analyzing'){
  const action=node('div',undefined,'reanalysis-actions'),select=document.createElement('select');select.setAttribute('aria-label','Модель повторного анализа');
  pool.filter(c=>c.kind==='dialog'&&c.enabled&&c.approved&&c.verified).forEach(c=>select.add(new Option(c.name+' · '+c.model,c.id)));
  const regulationSelect=document.createElement('select');regulationSelect.setAttribute('aria-label','Регламент повторного анализа');regulationSelect.add(new Option('Исходная версия регламента',''));regulationPool.filter(r=>!r.archived).forEach(r=>regulationSelect.add(new Option(r.name+' · версия '+r.version,r.id)));
  action.append(select,regulationSelect,button('Повторный анализ',async()=>{try{await work('jobs.reanalyze',{jobId:job.id,dialogId:select.value,regulationId:regulationSelect.value});await loadJobs();}catch{}}));
  detailPanel.append(node('h2','Другой анализ без повторного распознавания'),action);
 }
 const versions=node('details');versions.append(node('summary','История версий'));versions.ontoggle=async()=>{if(!versions.open||versions.dataset.loaded)return;try{const items=await request('jobs.versions',{jobId:job.id});items.forEach(item=>{const row=node('div',undefined,'version-export-row');row.append(node('p',new Date(item.created).toLocaleString('ru-RU')+' · '+item.job.dialog.name+' · '+item.job.dialog.model+(item.job.review?' · с ручной правкой':''),'note'),button('Экспорт этой версии',()=>exportReport([job.id],{[job.id]:item.versionId})));versions.append(row);});versions.dataset.loaded='true';}catch(e){notify(e.message,true);}};detailPanel.append(versions);
 if(['queued','transcribing','analyzing'].includes(job.state))detailPanel.append(button('Остановить обработку',async()=>{try{await work('jobs.cancel',{jobId:job.id});await loadJobs();}catch{}}));
 if(job.state==='error'||job.state==='interrupted'||job.state==='cancelled')detailPanel.append(button('Повторить обработку',async()=>{try{await work('jobs.retry',{jobId:job.id});await loadJobs();}catch{}}));
 }
 function syncStatistics(stats){
  if(typeof statsRecords==='undefined'||!Array.isArray(stats))return;
  statsRecords.splice(0,statsRecords.length,...stats);
  stats.forEach(row=>{statsNames[row.id]=row.name;});
  const people=document.getElementById('stats-people');if(people)people.replaceChildren();
  if(people){const all=button('Общая сводка',()=>{statsPerson='all';renderStats();},'sub');all.dataset.person='all';people.append(all);
  [...new Set(statsRecords.map(r=>r.id))].forEach(id=>{const b=button(statsNames[id],()=>{statsPerson=id;renderStats();},'sub');b.dataset.person=id;people.append(b);});}
  if(typeof renderStats==='function')renderStats();
  const caption=document.getElementById('stats-caption');if(caption)caption.textContent=caption.textContent.replace('демонстрационные данные','локальная история');
  const badge=document.querySelector('[data-screen=summary] .pill');if(badge)badge.textContent='Локальные данные';
  const log=document.getElementById('import-logs');if(log){log.replaceChildren();stats.forEach(job=>{const row=node('article');row.append(node('strong',job.title+' · '+(stateNames[job.state]||job.state)),node('small',new Date(job.created).toLocaleString('ru-RU')+' · '+job.name+(job.error?' · '+job.error:'')));log.append(row);});}
 }


 function exportReport(fixedIds=null,versions={}){
  const modal=document.createElement('dialog');modal.className='report-export-dialog';
  modal.innerHTML='<h2>Экспорт в Excel</h2><label>Область экспорта<select name="scope"><option value="filtered">По фильтрам списка звонков</option><option value="selected">Выбранные звонки</option><option value="all">Все звонки</option></select></label><p class="export-count note"></p><p class="note">Последняя завершённая версия анализа. Незавершённые записи не считаются проверенными. Историческая версия фиксируется при экспорте из истории звонка.</p><p class="export-status" role="status"></p><div class="form-actions"></div>';
  const scope=modal.querySelector('select');if(fixedIds)scope.hidden=true;const allIds=[...allJobIds],chosenIds=[...selectedJobIds],visibleIds=[...filteredIds];
  const ids=()=>fixedIds?[...fixedIds]:scope.value==='selected'?chosenIds:scope.value==='all'?allIds:visibleIds;
  let busy=false;
  const start=button('Выбрать файл и экспортировать',async()=>{
   const selection=ids();if(!selection.length)return;
   busy=true;scope.disabled=true;update();modal.querySelector('.export-status').textContent='Выберите путь сохранения. Затем начнётся формирование отчёта…';
   try{const result=await work('jobs.xlsx',{jobIds:selection,versions},start);if(!result.cancelled)modal.close();else modal.querySelector('.export-status').textContent='Сохранение отменено.';}catch(e){modal.querySelector('.export-status').textContent=e.message;}finally{busy=false;scope.disabled=false;update();}
  },'solid');
  const cancel=button('Отмена',async()=>{if(busy){try{await request('jobs.exportCancel');modal.querySelector('.export-status').textContent='Останавливаем экспорт…';}catch(e){notify(e.message,true);}}else modal.close();});
  const update=()=>{modal.querySelector('.export-count').textContent='Звонков: '+ids().length+(fixedIds?' · выбранная историческая версия':'');start.disabled=busy||!ids().length;cancel.textContent=busy?'Отменить экспорт':'Отмена';};
  if(!fixedIds&&selectedJobIds.size)scope.value='selected';scope.onchange=update;modal.querySelector('.form-actions').append(cancel,start);
  modal.addEventListener('cancel',e=>{if(busy){e.preventDefault();cancel.click();}});
  modal.addEventListener('close',()=>modal.remove());document.body.append(modal);update();modal.showModal();
 }
 function fillFilterOptions(operators,topics){
  if(!filterBar)return;
  const person=filterBar.elements.person.value,topic=filterBar.elements.topic.value;
  filterBar.elements.person.replaceChildren(new Option('Все операторы',''));
  (operators||[]).forEach(name=>filterBar.elements.person.add(new Option(name,name)));
  if([...filterBar.elements.person.options].some(option=>option.value===person))filterBar.elements.person.value=person;
  filterBar.elements.topic.replaceChildren(new Option('Все темы',''));
  (topics||[]).forEach(name=>filterBar.elements.topic.add(new Option(name,name)));
  if([...filterBar.elements.topic.options].some(option=>option.value===topic))filterBar.elements.topic.value=topic;
 }
 function listQuery(){return {page:listPage,pageSize:listPageSize,from:filterBar?.elements.from.value||'',to:filterBar?.elements.to.value||'',person:filterBar?.elements.person.value||'',topic:filterBar?.elements.topic.value||'',violation:!!filterBar?.elements.violation.checked,bucket,query:document.getElementById('q').value.trim().toLowerCase()};}
 let listTimer,listGeneration=0;function reloadList(){listPage=1;clearTimeout(listTimer);listTimer=setTimeout(()=>loadJobs().catch(e=>notify(e.message,true)),200);}
 async function loadJobs(){
  if(!native)return;const generation=++listGeneration;const pagerBusy=document.querySelector('.call-pager');if(pagerBusy)pagerBusy.querySelectorAll('button').forEach(button=>button.disabled=true);const result=await request('jobs.page',listQuery());if(generation!==listGeneration)return;listPage=result.page||1;jobs=result.items||[];filteredIds=result.ids||[];allJobIds=result.allIds||[];fillFilterOptions(result.operators,result.topics);try{syncStatistics(result.stats);}catch{}
  const tbody=document.querySelector('.call-table tbody');tbody.replaceChildren();
  for(const job of jobs){
   const tr=document.createElement('tr');
   for(const value of [job.person,job.title,job.duration?Math.floor(job.duration/60)+':'+String(Math.floor(job.duration%60)).padStart(2,'0'):'—',jobWhen(job),stateNames[job.state]||job.state,job.outcome||'Не определён'])tr.append(node('td',value));
   if(!job.callDate)tr.children[3].title='Показана дата добавления: дата звонка не указана';
   tr.append(node('td',job.conflict?'Уход к конкуренту':'—'));
   if(job.file&&!job.duration&&!durationPending.has(job.id)){durationPending.add(job.id);const metadata=new Audio();metadata.preload='metadata';metadata.onloadedmetadata=()=>{if(Number.isFinite(metadata.duration))request('jobs.duration',{jobId:job.id,duration:metadata.duration}).catch(()=>{});metadata.removeAttribute('src');metadata.load();};metadata.src='https://audio.skyinsight.example/'+encodeURIComponent(job.file);}
   const td=document.createElement('td');const selection=document.createElement('input');selection.type='checkbox';selection.checked=selectedJobIds.has(job.id);selection.setAttribute('aria-label','Выбрать звонок '+job.title);selection.onchange=()=>selection.checked?selectedJobIds.add(job.id):selectedJobIds.delete(job.id);td.append(selection,button('Подробнее',()=>openJob(job,{record:true})));tr.append(td);tr.dataset.jobId=job.id;tbody.append(tr);
  }
  const from=filterBar?.elements.from.value||'',to=filterBar?.elements.to.value||'';
  const empty=document.querySelector('.call-journal>.empty-description');
  if(empty){empty.textContent=result.inverted||from&&to&&from>to?'Дата «с» позже даты «по». Поменяйте границы периода.':'По выбранным фильтрам звонков нет. Измените дату, оператора, тему, поиск или снимите фильтр статуса и нарушения.';empty.hidden=result.total>0;}
  const caption=document.querySelector('.call-journal>.note');
  const start=result.total?((result.page-1)*result.pageSize)+1:0,end=result.total?start+jobs.length-1:0;
  const known=result.allIds||[];if(caption)caption.textContent=!known.length?'Записей пока нет. Откройте импорт, выберите подключения и загрузите первый звонок.':!result.total?(result.inverted?'Дата «с» позже даты «по». Поменяйте границы периода.':'По выбранным фильтрам звонков нет. Измените дату, оператора, тему, поиск или снимите фильтр статуса и нарушения.'):result.total===known.length&&jobs.length===result.total?'Записей: '+result.total+' · локальная история':'Показано: '+start+'–'+end+' из '+result.total;
  const pager=document.querySelector('.call-pager');
  if(pager){pager.hidden=result.total<=result.pageSize;pager.querySelector('[data-page=back]').disabled=result.page<=1;pager.querySelector('[data-page=next]').disabled=result.page*result.pageSize>=result.total;pager.querySelector('span').textContent=result.total?start+'–'+end+' из '+result.total:'';}
  const counts={ready:result.ready||0,listen:result.listen||0,errors:result.errors||0,conflict:result.conflict||0};
  document.querySelectorAll('[data-bucket-btn]').forEach(b=>{const count=b.querySelector('.count');if(count)count.textContent=counts[b.dataset.bucketBtn]||0;});
  if(detail){const draft=reviewDraft(),previous=cardStamp(detail);try{const current=await request('jobs.get',{jobId:detail.id});if(cardStamp(current)===previous)detail=current;else openJob(current,{draft,loaded:true});}catch{}}
 }
 if(native){
  document.getElementById('upload').onclick=()=>show('import');
  filterBar=node('form',undefined,'call-filters');
  filterBar.innerHTML='<label>Дата звонка с<input name="from" type="date"></label><label>по<input name="to" type="date"></label><label>Оператор<select name="person"><option value="">Все операторы</option></select></label><label>Тема<select name="topic"><option value="">Все темы</option></select></label><label class="call-filter-check">Нарушения<input name="violation" type="checkbox"></label><button type="button" class="page-action">Сбросить фильтр</button>';
  document.querySelector('.call-journal .note').after(filterBar);
  filterBar.addEventListener('input',reloadList);
  filterBar.querySelector('button').onclick=()=>{filterBar.reset();document.getElementById('q').value='';bucket='';document.querySelectorAll('[data-bucket-btn]').forEach(b=>b.setAttribute('aria-pressed','false'));reloadList();};
  document.getElementById('q').addEventListener('input',reloadList);
  document.querySelectorAll('[data-bucket-btn]').forEach(b=>b.addEventListener('click',()=>{bucket=b.getAttribute('aria-pressed')==='true'?b.dataset.bucketBtn:'';reloadList();}));
  const pager=node('div',undefined,'call-pager');const step=delta=>{const current=document.querySelector('.call-pager');const control=current?.querySelector(delta<0?'[data-page=back]':'[data-page=next]');if(!control||control.disabled)return;listPage+=delta;current.querySelectorAll('button').forEach(item=>item.disabled=true);loadJobs().catch(e=>notify(e.message,true));};const back=button('Назад',()=>step(-1),'page-action');back.dataset.page='back';const next=button('Далее',()=>step(1),'page-action');next.dataset.page='next';pager.append(back,node('span',''),next);document.querySelector('.call-table-scroll').after(pager);
  const errorFilter=button('',()=>{const selected=errorFilter.getAttribute('aria-pressed')==='true';document.querySelectorAll('[data-bucket-btn]').forEach(b=>b.setAttribute('aria-pressed','false'));bucket=selected?'':'errors';errorFilter.setAttribute('aria-pressed',String(!selected));reloadList();},'item');
  errorFilter.dataset.bucketBtn='errors';errorFilter.setAttribute('aria-pressed','false');errorFilter.append(node('span','Ошибки и отмены','name'),node('span','0','count'));
  document.querySelector('[data-bucket-btn=conflict]').after(errorFilter);
  document.querySelectorAll('[data-side=calls] [data-open]').forEach(b=>b.hidden=true);
  document.querySelectorAll('[data-call]').forEach(a=>a.hidden=true);
  document.getElementById('stats-from').value=new Date().toLocaleDateString('en-CA');document.getElementById('stats-to').value=new Date().toLocaleDateString('en-CA');
  const oldRenderStats=renderStats;renderStats=function(){oldRenderStats();const caption=document.getElementById('stats-caption');caption.textContent=caption.textContent.replace('демонстрационные данные','локальная история');document.querySelectorAll('#stats-metrics small').forEach(el=>el.textContent=el.textContent.replace('в обработке','не завершено'));};
  const importSide=document.querySelector('[data-side=import]');if(importSide){importSide.replaceChildren(node('h2','Новая обработка'),node('p','1. Настройте и проверьте подключения.','note'),node('p','2. Укажите оператора и регламент.','note'),node('p','3. Выберите файлы для отправки.','note'));}
  async function loadBackups(){const backups=await request('jobs.backups');const list=document.querySelector('[data-screen=history] .structured-list');list.replaceChildren();if(!backups.length){list.append(node('p','Резервных копий базы пока нет. Создайте первую копию перед изменением данных.','empty-description'));return;}backups.forEach(item=>{const row=node('article',undefined,'structured-row');row.append(node('h2',item.name),node('p',new Date(item.created).toLocaleString('ru-RU')+' · '+Math.ceil(item.bytes/1024)+' КБ','note'));list.append(row);});}
  const originalShow=show;
  show=function(id){detail=null;detailPanel.hidden=true;originalShow(id);if(id==='calls'){document.querySelectorAll('[data-call]').forEach(a=>a.hidden=true);loadJobs().catch(e=>notify(e.message,true));}if(id==='history')loadBackups().catch(e=>notify(e.message,true));if(id==='storage')loadActivity().catch(e=>notify(e.message,true));if(id==='import'){document.getElementById('import-draft').hidden=true;document.getElementById('import-progress').hidden=true;}};
  const reports=document.querySelector('[data-screen=reports]');reports.querySelector('.hint').textContent='XLSX содержит текущие результаты и параметры; JSON сохраняет полный текст. PDF доступен в карточке звонка.';reports.append(button('Экспорт в Excel',()=>exportReport()));reports.append(button('Экспортировать результаты JSON',async()=>{try{await work('jobs.export');}catch{}}));
  const history=document.querySelector('[data-screen=history]');history.querySelector('.hint').textContent='Архив содержит согласованный снимок SQLite и оригиналы аудио. Ключи не включаются.';history.append(button('Восстановить из архива',async()=>{try{await work('jobs.restore');await loadJobs();await loadBackups();await loadActivity();}catch{}}));history.append(button('Создать резервную копию',async()=>{try{const r=await work('jobs.backup');const p=node('p',r.name+' · '+r.message,'note');history.append(p);loadBackups().catch(()=>{});await loadActivity();}catch{}}));
 }
 if(native){
  const retention=node('section',undefined,'connection-manager');retention.innerHTML='<h2>Срок хранения звонков</h2><p class="note">Срок считается от добавления записи. Пустое значение отключает политику. Очистка требует отдельного просмотра и подтверждения. Копии и журналы имеют отдельные сроки. Выгрузки вне папки приложения этим действием не очищаются.</p><form><label>Дней хранения<input name="days" type="number" min="1" max="36500"></label><label>Дней хранения резервных копий<input name="backupDays" type="number" min="1" max="36500"></label><label>Дней хранения журналов<input name="auditDays" type="number" min="1" max="36500"></label><label>Основание политики<textarea name="reason" required maxlength="10000"></textarea></label><button class="solid" type="submit">Сохранить срок хранения</button></form><div class="retention-preview" role="status"></div>';
  settings.append(retention);const form=retention.querySelector('form'),preview=retention.querySelector('.retention-preview');
  request('retention.read').then(policy=>{form.elements.days.value=policy.callDays??'';form.elements.backupDays.value=policy.backupDays??'';form.elements.auditDays.value=policy.auditDays??'';form.elements.reason.value=policy.reason||'';}).catch(e=>notify(e.message,true));
  form.onsubmit=async e=>{e.preventDefault();try{await work('retention.save',{days:form.elements.days.value?Number(form.elements.days.value):null,backupDays:form.elements.backupDays.value?Number(form.elements.backupDays.value):null,auditDays:form.elements.auditDays.value?Number(form.elements.auditDays.value):null,reason:form.elements.reason.value});preview.replaceChildren();}catch{}};
  retention.append(button('Посмотреть записи для очистки',async()=>{try{
   const result=await request('retention.preview');preview.replaceChildren(node('p','К удалению: звонков '+result.preview.calls.length+' · копий '+(result.preview.storage?.backups.length||0)+' · строк журналов '+(result.preview.storage?.audit.length||0)));
   const list=node('ul');for(const call of result.preview.calls.slice(0,50))list.append(node('li',call.title+' · '+call.created));preview.append(list);
   if(result.preview.calls.length>50)preview.append(node('p','Показаны первые 50 записей. Всего: '+result.preview.calls.length,'note'));
   for(const backup of result.preview.storage?.backups||[])preview.append(node('p','Копия: '+backup.file+' · '+backup.modified,'note'));
   if(result.preview.calls.length||(result.preview.storage?.backups.length||0)||(result.preview.storage?.audit.length||0))preview.append(button('Подтвердить очистку',async()=>{try{const r=await work('retention.delete',{token:result.token});if(!r.cancelled){preview.replaceChildren(node('p',r.message));await loadJobs();}}catch{}}));
  }catch(e){notify(e.message,true);}}));
 }

 refresh().catch(e=>notify(e.message,true));loadJobs().catch(e=>notify(e.message,true));
})();
