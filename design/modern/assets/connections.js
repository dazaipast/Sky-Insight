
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
 ['gigaam','GigaAM API',['audio'],'https://server.example:8443/v1','gigaam-v3-e2e-rnnt','API-ключ','Распознавание на другом компьютере. Укажите HTTPS-адрес этого компьютера, модель gigaam-v3-e2e-rnnt и ключ. Отчёт выбирается отдельным подключением.'],
 ['compatible','Совместимый сервер',['audio','dialog'],'https://your-server.example/v1','model-id','API-ключ','Отдельно проверяются Chat Completions и multipart audio/transcriptions.']
 ];
 let pool=[],jobs=[],sequence=0,editing=null,detail=null,bucket='',filterBar=null,listPage=1,filteredIds=[],allJobIds=[];const durationPending=new Set();const selectedJobIds=new Set();const listPageSize=50;
 const pending=new Map();
 const request=(action,payload={},files=null)=>{
  if(!native)return Promise.reject(new Error('Эта операция доступна в Windows-приложении.'));
  return new Promise((resolve,reject)=>{const id='connect-'+(++sequence);pending.set(id,{resolve,reject,timer:0});arm(id);if(files)window.chrome.webview.postMessageWithAdditionalObjects({id,action,...payload},files);else window.chrome.webview.postMessage({id,action,...payload});});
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
 area.querySelector('.connection-intro').remove();settings.querySelector('.settings-heading .note')?.remove();
 const serverActions=node('div',undefined,'server-page-actions');const addConnection=document.getElementById('new-connection');const pingAll=button('Проверить все',async()=>{pingAll.disabled=true;pingAll.classList.add('checking');try{const result=await request('connections.pingAll');for(const item of result.results){const card=document.querySelector('[data-connection-id="'+item.id+'"]');if(!card)continue;let status=card.querySelector('.connection-ping-status');if(!status){status=node('p',undefined,'connection-ping-status');card.append(status);}const meanings={200:'Доступен',204:'Доступен',301:'Перенаправление',302:'Перенаправление',307:'Перенаправление',308:'Перенаправление',400:'Некорректный запрос',401:'Сервер отвечает, нужна авторизация',403:'Сервер отвечает, доступ запрещён',404:'Сервер отвечает',405:'Метод не поддерживается',429:'Превышен лимит запросов',500:'Ошибка сервера',502:'Ошибка шлюза',503:'Сервис недоступен',504:'Тайм-аут шлюза'};status.textContent=item.status?'HTTP '+item.status+' · '+(meanings[item.status]||(item.status<300?'Доступен':'Сервер ответил')):'Нет соединения';status.dataset.reachable=String(item.reachable);status.dataset.ok=String(item.status>=200&&item.status<300);if(!matchMedia('(prefers-reduced-motion: reduce)').matches)status.animate([{opacity:0,transform:'translateY(4px)'},{opacity:1,transform:'translateY(0)'}],{duration:220,easing:'ease-out'});}notice.textContent="";}catch(e){notify(e.message,true);}finally{pingAll.disabled=false;pingAll.classList.remove('checking');}},'page-action ping-all-connections');pingAll.innerHTML='<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 12h4l3-8 4 16 3-8h4"/></svg><span>Проверить все</span>';serverActions.append(addConnection,pingAll);area.prepend(serverActions);

 document.getElementById('new-connection').innerHTML='<span aria-hidden="true">＋</span> Добавить';
 const dialog=document.createElement('dialog');dialog.id='connection-dialog';dialog.setAttribute('aria-labelledby','connection-title');
 dialog.innerHTML='<form id="connection-editor"><div class="connection-dialog-top"><h2 id="connection-title">Новое подключение</h2><button type="button" id="close-connection" aria-label="Закрыть">×</button></div><div class="connection-form-grid"><label>Провайдер<select name="provider"></select></label><label>Назначение<select name="kind"></select></label><label>Название<input name="name" required maxlength="120"></label><label>Модель<input name="model" list="model-suggestions" required placeholder="Точный идентификатор модели"></label><label class="wide">Адрес API<input name="endpoint" required type="url"></label><label><span id="folder-label">ID каталога / проекта</span><input name="folder" autocomplete="off"></label><label>Авторизация<select name="auth"><option value="bearer">API-ключ / access token</option><option value="oauth">Сбер Authorization key (OAuth)</option></select></label><label><span id="secret-label">Ключ</span><input name="secret" type="password" autocomplete="new-password" placeholder="Не изменять сохранённый ключ"></label><label>Тайм-аут, секунд<input name="timeout" type="number" min="15" max="600" value="120" required></label></div><p id="provider-help" class="note"></p><label class="connection-check"><input name="speakerLabeling" type="checkbox">SpeechKit v3: разделение двух голосов в смешанной моно записи (не определяет роли)</label><label class="connection-check"><input name="idAnalysis" type="checkbox">Строгий анализ по ID реплик (сервер с поддержкой JSON Schema)</label><label class="connection-check"><input name="textRoles" type="checkbox">Автоматически назначать роли «Оператор / клиент» перед анализом (два запроса API)</label><label class="connection-check"><input name="enabled" type="checkbox" checked>Подключение включено</label><label class="connection-check"><input name="approved" type="checkbox">Этот адрес и провайдер разрешены для выбранных данных</label><p class="note">Сохранение не отправляет записи. Проверка анализа использует синтетический диалог; проверка аудио отправляет выбранный учебный файл и может тарифицироваться.</p><p id="connection-error" role="alert"></p><div class="form-actions"><button type="button" id="cancel-connection">Отмена</button><button type="button" id="import-connection-key">Импорт ключа</button><button type="submit" class="solid">Сохранить</button></div></form>';
 document.body.append(dialog);
 const suggestions=document.createElement('datalist');suggestions.id='model-suggestions';dialog.append(suggestions);
 const modelSuggestions={yandex:['general','deferred-general','yandexgpt-5.1','aliceai-llm','aliceai-llm-flash','deepseek-v4.1-flash','qwen3.6-35b-a3b'],openai:['gpt-4o-mini-transcribe','gpt-4o-transcribe','gpt-4o-transcribe-diarize','whisper-1','gpt-6.2-sol'],anthropic:['claude-sonnet-5-5','claude-haiku-5-5','claude-opus-5-5'],gemini:['gemini-4-neon','gemini-4-carbon'],gigachat:['GigaChat','GigaChat-Pro','GigaChat-Max'],mistral:['voxtral-mini-latest','mistral-small-latest','mistral-large-latest'],deepseek:['deepseek-chat','deepseek-reasoner'],qwen:['qwen-plus','qwen-max','qwen-turbo'],deepgram:['nova-3'],assembly:['universal-2','assemblyai-stt-3-7'],local:['whisper-large-v3','parakeet-tdt-0.6b-v3','Qwen3-8B']};
 const form=dialog.querySelector('form'),fields=form.elements;
 const advanced=node('details',undefined,'connection-advanced');advanced.append(node('summary','Дополнительные параметры'));const advancedGrid=node('div',undefined,'connection-form-grid');advanced.append(advancedGrid);
 for(const name of ['folder','auth','timeout'])advancedGrid.append(fields[name].closest('label'));
 for(const name of ['speakerLabeling','idAnalysis','textRoles'])advanced.append(fields[name].closest('label'));
 form.querySelector('#provider-help').after(advanced);
 const stateGroup=node('div',undefined,'connection-state-options');for(const name of ['enabled','approved'])stateGroup.append(fields[name].closest('label'));advanced.after(stateGroup);
 const intro=node('p','Провайдер, модель и доступ к API','connection-editor-intro');form.querySelector('.connection-dialog-top').after(intro);
 for(const id of ['cancel-connection','import-connection-key'])document.getElementById(id).classList.add('page-action');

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
  [...pool].sort((a,b)=>(a.kind==='audio'?0:1)-(b.kind==='audio'?0:1)).forEach(c=>{
   const row=node('article',undefined,'saved-connection model-connection-card'),info=node('div');row.dataset.connectionId=c.id;
   const icon=node('div',undefined,'connection-card-icon');icon.innerHTML='<svg width=24 height=24 viewBox="0 0 24 24" fill=none stroke=currentColor stroke-width=1.6 stroke-linecap=round stroke-linejoin=round aria-hidden=true><path d="'+(c.kind==='audio'?'M5 9v6m5-10v14m5-12v10m5-7v4':'M4 4h16v6H4zm0 10h16v6H4zM8 7h.01M8 17h.01M12 7h5m-5 10h5')+'"/></svg>';row.append(icon);
   info.append(node('h3',c.name),node('p',(c.kind==='audio'?'Распознавание':'Анализ')+' · '+c.model,'note'));
   const state=node('span',!c.enabled?'Отключено':!c.approved?'Не разрешено':c.verified?'Проверено':'Нужна проверка','connection-badge');state.dataset.ready=String(c.enabled&&c.approved&&c.verified);
   const actions=node('div',undefined,'connection-row-actions');
   actions.append(button('Настроить',()=>openEditor(c)),button(c.kind==='audio'?'Проверить на файле':'Проверить',async e=>{try{const result=await work(c.kind==='audio'?'connections.testAudio':'connections.check',{connectionId:c.id},e.currentTarget);await refresh();if(result.jobId){show('calls');await loadJobs();openJob({id:result.jobId});}}catch{}}),button('Удалить',()=>{const confirmDialog=document.createElement('dialog');const title=node('h2','Удалить подключение?');const text=node('p',c.name+' будет удалено вместе с ключом. История звонков сохраняется.');const actions=node('div',undefined,'form-actions');actions.append(button('Отмена',()=>confirmDialog.close()),button('Удалить',async()=>{try{await work('connections.delete',{connectionId:c.id});confirmDialog.close();await refresh();}catch{}},'solid'));confirmDialog.append(title,text,actions);document.body.append(confirmDialog);confirmDialog.addEventListener('close',()=>confirmDialog.remove());confirmDialog.showModal();}));
   if(c.kind==='dialog')actions.append(button('Список моделей',async e=>{try{const result=await work('connections.models',{connectionId:c.id},e.currentTarget);const chooser=document.createElement('dialog');chooser.className='model-chooser';chooser.append(node('h2','Модели аккаунта'),node('p','Выбор модели сбросит результат проверки подключения.','note'));result.models.forEach(model=>chooser.append(button(model,async()=>{try{await work('connections.save',{connection:{...c,model,secret:''}});chooser.close();await refresh();}catch{}})));chooser.append(button('Закрыть',()=>chooser.close()));chooser.addEventListener('close',()=>chooser.remove());document.body.append(chooser);chooser.showModal();}catch{}}));
   for(const action of [...actions.children]){const label=action.textContent;if(!['Настроить','Удалить'].includes(label)){action.remove();continue;}const path=label==='Настроить'?'M4 7h16M4 17h16M8 4v6m8 4v6':'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7';action.innerHTML='<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="'+path+'"/></svg>';action.append(node('span',label));}
   const pingStatus=node('p','', 'connection-ping-status');pingStatus.setAttribute('aria-live','polite');row.append(info,state,actions,pingStatus);list.append(row);
  });
 }
 // Separate persistent native processing from the educational browser demonstration.
 const importScreen=document.querySelector('[data-screen=import]');
 const realImport=node('div',undefined,'native-import');
 realImport.innerHTML='<h2>Обработка записей</h2><p class="note">Оригиналы, очередь и результаты сохраняются на этом компьютере. После выбора файлов начнётся отправка выбранным провайдерам.</p><form id="native-job-form"><label>Оператор<select name="person" required><option value="">Добавьте оператора в разделе «Данные»</option></select></label><label>Версия мягкого регламента<select name="regulation" required><option value="">Импортируйте регламент в разделе «Данные»</option></select></label><p class="note" id="selected-connections-caption"></p><button class="solid native-start" type="submit">Начать обработку</button><button type="button" class="page-action" id="go-connections">Настроить подключения</button></form><p id="native-job-status" role="status"></p>';
 if(native){const badge=importScreen.querySelector('.pill');if(badge)badge.remove();const hint=importScreen.querySelector(':scope>.note');if(hint)hint.textContent='Выберите проверенные подключения в настройках и загрузите записи звонков.';document.getElementById('import-draft').hidden=true;document.getElementById('import-progress').hidden=true;importScreen.append(realImport);}
 const jobForm=realImport.querySelector('form');
 const importRegulationField=jobForm.elements.regulation;
 const startProcessing=jobForm.querySelector('.native-start');startProcessing.innerHTML='<span class="processing-wave" aria-hidden="true"><svg viewBox="0 0 480 100" preserveAspectRatio="none"><path d="M0 30Q30 10 60 30T120 30T180 30T240 30T300 30T360 30T420 30T480 30V100H0Z"/></svg></span><svg class="processing-icon" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path class="processing-bar bar-one" d="M4 10v4"/><path class="processing-bar bar-two" d="M8 7v10"/><path class="processing-bar bar-three" d="M12 9v6"/><path class="processing-play" d="m17 7 5 5-5 5z"/></svg><span class="processing-label">Начать обработку</span>';

 let directoryData={centers:[],operators:[]};
 let selectedDirectoryCenter='';
 async function loadDirectory(){
  directoryData=await request('directory.list');
  if(filterBar)fillFilterOptions([...filterBar.elements.person.options].map(o=>o.value).filter(Boolean),[]);
  const selected=jobForm.elements.person.value||localStorage.getItem('sky-native-operator')||'';
  const select=jobForm.elements.person;select.replaceChildren(new Option('Выберите оператора',''));
  directoryData.centers.filter(c=>!c.archived).forEach(center=>{const group=document.createElement('optgroup');group.label=center.name;directoryData.operators.filter(o=>o.centerId===center.id&&!o.archived).forEach(o=>group.append(new Option(o.name,o.id)));select.append(group);});
  if([...select.options].some(o=>o.value===selected))select.value=selected;
  select.onchange=()=>localStorage.setItem('sky-native-operator',select.value);
  renderImportOperators();renderSummaryPeople();
  const list=document.getElementById('native-centers');if(!list)return;list.replaceChildren();
  if(!directoryData.centers.length){list.append(button('+ Колл-центр',()=>inlineCenter(),'page-action'));list.append(node('p','Добавьте колл-центр, затем операторов. Они появятся в выборе при импорте звонков.','empty-description'));
   let legacy=[];try{legacy=JSON.parse(localStorage.getItem('sky-centers')||'[]');}catch{}
   if(Array.isArray(legacy)&&legacy.length)list.append(button('Перенести колл-центры из предыдущего макета',async()=>{try{await work('directory.importLegacy',{centers:legacy});await loadDirectory();}catch{}}));
   return;}
  if(!directoryData.centers.some(c=>c.id===selectedDirectoryCenter))selectedDirectoryCenter=directoryData.centers[0]?.id||'';
  const centerBar=node('div',undefined,'center-tabs-bar');const tabs=node('div',undefined,'center-tabs');tabs.setAttribute('role','group');tabs.setAttribute('aria-label','Колл-центры');
  for(const c of directoryData.centers){const tab=button(c.name+(c.archived?' · Архив':''),()=>{if(selectedDirectoryCenter===c.id)return;selectedDirectoryCenter=c.id;loadDirectory().catch(e=>notify(e.message,true));},'page-action center-tab');tab.setAttribute('aria-pressed',String(c.id===selectedDirectoryCenter));const label=node('span',tab.textContent);tab.innerHTML='<svg width=16 height=16 viewBox="0 0 24 24" fill=none stroke=currentColor stroke-width=1.6 stroke-linecap=round stroke-linejoin=round aria-hidden=true><path d="M4 13v-1a8 8 0 0 1 16 0v1M4 12h3v7H4zM17 12h3v7h-3zM20 19a3 3 0 0 1-3 3h-4"/></svg>';tab.append(label);tabs.append(tab);}
  const centerHeader=node('div',undefined,'center-switch-header');const addCenter=button('',()=>inlineCenter(),'page-action center-add-inline');addCenter.innerHTML='<svg width=16 height=16 viewBox="0 0 24 24" fill=none stroke=currentColor stroke-width=1.7 stroke-linecap=round aria-hidden=true><path d="M12 5v14M5 12h14"/></svg><span>Добавить</span>';centerHeader.append(node('h3','Выберите колл-центр'),addCenter);centerBar.append(centerHeader,tabs);list.append(centerBar);

  directoryData.centers.filter(c=>c.id===selectedDirectoryCenter).forEach(center=>{
   const article=node('article',undefined,'directory-center');article.append(node('h3',center.name+(center.archived?' · Архив':'')),node('p',center.address,'note'));
   const actions=node('div',undefined,'connection-row-actions');
   if(!center.archived){actions.append(button('Добавить оператора',()=>editDirectory('operator',{centerId:center.id})),button('Архивировать',async()=>{try{await work('directory.archive',{entityId:center.id,center:true});await loadDirectory();}catch{}}));}
   if(center.archived)actions.append(button('Восстановить',async()=>{try{await work('directory.archive',{entityId:center.id,center:true,archived:false});await loadDirectory();}catch{}}));
   actions.append(button('Удалить колл-центр',()=>deleteCenter(center),'page-action center-delete'));
   const actionIcons={'Добавить оператора':'M15 20v-2a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v2M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0M19 8v6m-3-3h6','Архивировать':'M4 4h16v5H4zM6 9v11h12V9M10 13h4','Восстановить':'M4 4h16v5H4zM6 9v11h12V9m-9 6 3-3 3 3m-3-3v6','Удалить колл-центр':'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7'};
   for(const action of actions.children){const label=action.textContent,path=actionIcons[label];if(!path)continue;action.classList.add('center-action-icon');const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 24 24');svg.setAttribute('aria-hidden','true');const line=document.createElementNS(svg.namespaceURI,'path');line.setAttribute('d',path);svg.append(line);action.replaceChildren(svg,node('span',label));}

   const title=article.querySelector('h3');title.tabIndex=0;title.setAttribute('role','button');title.title='Изменить название';title.onclick=()=>inlineCenter(center,article);title.onkeydown=e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();inlineCenter(center,article);}};const pencil=button('',()=>inlineCenter(center,article),'page-action operator-edit');pencil.setAttribute('aria-label','Изменить '+center.name);pencil.innerHTML='<svg width=17 height=17 viewBox="0 0 24 24" fill=none stroke=currentColor stroke-width=1.7 aria-hidden=true><path d="m15 5 4 4M4 20l4-1L20 7a2.8 2.8 0 0 0-4-4L4 15z"/></svg>';const titleRow=node('div',undefined,'center-title-row');title.before(titleRow);titleRow.append(title,pencil);
   article.append(actions);
   const members=node('ul',undefined,'directory-members');members.setAttribute('aria-label','Операторы: '+center.name);
   article.dataset.centerId=center.id;
   directoryData.operators.filter(o=>o.centerId===center.id).forEach(operator=>{
    const row=node('li',undefined,'directory-operator');row.dataset.operatorId=operator.id;
    const identity=node('div',undefined,'operator-identity');identity.append(node('span',operator.name+(operator.archived?' · Архив':''),'operator-fullname'));row.append(identity);
    if(!center.archived&&!operator.archived){
     const edit=button('',()=>editOperatorName(operator,identity),'page-action operator-edit');edit.title='Изменить оператора';edit.setAttribute('aria-label','Изменить '+operator.name);edit.innerHTML='<svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m15 5 4 4M4 20l4-1L20 7a2.8 2.8 0 0 0-4-4L4 15z"/></svg>';identity.append(edit);
     row.append(button('В архив',async()=>{try{await work('directory.archive',{entityId:operator.id,center:false});await loadDirectory();}catch{}}));
     const idLabel=node('label','ID','operator-id-field');const idInput=document.createElement('input');idInput.value=operator.accountingId||'';idInput.placeholder='Не указан';idInput.maxLength=120;idInput.setAttribute('aria-label','Учётный ID: '+operator.name);idLabel.append(idInput);row.append(idLabel);
     idInput.onchange=async()=>{idInput.disabled=true;try{await work('directory.operator',{operatorId:operator.id,centerId:operator.centerId,name:operator.name,accountingId:idInput.value});operator.accountingId=idInput.value.trim();idInput.value=operator.accountingId;}catch{ idInput.value=operator.accountingId||'';}finally{idInput.disabled=false;}};
     const move=button('',()=>{const modal=document.createElement('dialog');modal.className='directory-editor operator-transfer-dialog';const title=node('h2','Перенести оператора'),person=node('p',operator.name,'note'),form=document.createElement('form'),label=node('label','Колл-центр назначения'),target=document.createElement('select');for(const c of directoryData.centers.filter(c=>!c.archived&&c.id!==operator.centerId))target.add(new Option(c.name,c.id));label.append(target);const actions=node('div',undefined,'form-actions'),cancel=button('Отмена',()=>modal.close()),go=button('Перенести',()=>{});go.type='submit';go.className='solid';go.disabled=!target.options.length;actions.append(cancel,go);form.append(label,actions);form.onsubmit=async e=>{e.preventDefault();go.disabled=true;try{await work('directory.operator',{operatorId:operator.id,centerId:target.value,name:operator.name});modal.close();await loadDirectory();}catch{go.disabled=false;}};modal.append(title,person,form);modal.addEventListener('close',()=>modal.remove());modal.addEventListener('click',e=>{if(e.target===modal){const r=modal.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)modal.close();}});document.body.append(modal);modal.showModal();target.focus();},'page-action operator-move');move.setAttribute('aria-label','Перенести '+operator.name);move.title='Перенести в другой колл-центр';move.innerHTML='<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M4 7h15m-4-4 4 4-4 4M20 17H5m4-4-4 4 4 4"/></svg>';row.append(move);

    }
    if(!center.archived&&operator.archived)row.append(button('Восстановить',async()=>{try{await work('directory.archive',{entityId:operator.id,center:false,archived:false});await loadDirectory();}catch{}}));
    members.append(row);
   });
   members.classList.toggle('has-overflow',members.children.length>3);article.append(node('h4','Операторы','directory-members-title'),members);
   article.prepend(centerBar);list.append(article);
  });

 }
 function enhanceSelect(select){if(select.dataset.customSelect||select.hidden||select.multiple)return;
   const wrap=node('div',undefined,'filter-select');select.dataset.customSelect='true';select.after(wrap);wrap.append(select);
   const trigger=button('',()=>{},'filter-select-trigger');trigger.setAttribute('aria-haspopup','listbox');trigger.setAttribute('aria-expanded','false');
   function icon(kind){const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 24 24');svg.setAttribute('aria-hidden','true');svg.classList.add('select-icon',kind);const path=document.createElementNS(svg.namespaceURI,'path');path.setAttribute('d',kind==='chevron'?'m6 9 6 6 6-6':'m5 12 4 4L19 6');svg.append(path);return svg;}
   const caption=node('span');trigger.append(caption,icon('chevron'));
   const menu=node('div',undefined,'filter-select-menu');menu.hidden=true;menu.setAttribute('popover','manual');
   const search=document.createElement('input');search.type='search';search.className='filter-select-search';search.placeholder=select.name==='regulation'?'Найти регламент…':['person','importOperator'].includes(select.name)?'Найти оператора…':select.name==='topic'?'Найти тему…':'Найти…';search.setAttribute('aria-label',search.placeholder);
   const options=node('div',undefined,'filter-select-options');options.setAttribute('role','listbox');options.setAttribute('aria-label',select.name==='regulation'?'Регламент':select.name==='topic'?'Тема':'Оператор');
   menu.append(search,options);wrap.append(trigger,menu);select.hidden=true;
   let menuMotion=null,menuEpoch=0;
   function place(){if(menu.hidden)return;const r=trigger.getBoundingClientRect();const availableBelow=innerHeight-r.bottom-16;const availableAbove=r.top-16;const upward=availableBelow<180&&availableAbove>availableBelow;const available=Math.max(80,upward?availableAbove:availableBelow);options.style.maxHeight=Math.max(40,Math.min(280,available-68))+'px';menu.style.width=r.width+'px';menu.style.left=Math.max(8,Math.min(r.left,innerWidth-r.width-8))+'px';menu.style.top=(upward?Math.max(8,r.top-menu.offsetHeight-7):r.bottom+7)+'px';menu.style.transformOrigin=upward?'bottom':'top';}
   function close(){if(menu.hidden||trigger.getAttribute('aria-expanded')==='false')return;const epoch=++menuEpoch;trigger.setAttribute('aria-expanded','false');menuMotion?.cancel();const finish=()=>{if(epoch!==menuEpoch)return;menu.hidePopover();menu.hidden=true;};if(matchMedia('(prefers-reduced-motion: reduce)').matches){finish();return;}menuMotion=menu.animate([{opacity:1,transform:'translateY(0)'},{opacity:0,transform:'translateY(-5px)'}],{duration:140,easing:'ease-in'});menuMotion.finished.then(finish).catch(()=>{});}
   window.addEventListener('resize',place);document.addEventListener('scroll',place,true);
   function sync(){trigger.disabled=select.disabled;caption.textContent=select.selectedOptions[0]?.textContent||'';trigger.title=caption.textContent;}
   function render(){options.replaceChildren();for(const option of select.options){if(!option.textContent.toLocaleLowerCase().includes(search.value.trim().toLocaleLowerCase()))continue;const item=button('',()=>{select.value=option.value;sync();close();trigger.focus();select.dispatchEvent(new Event('input',{bubbles:true}));select.dispatchEvent(new Event('change',{bubbles:true}));},'filter-select-option');item.append(node('span',option.textContent),icon('tick'));item.disabled=option.disabled;item.setAttribute('role','option');item.setAttribute('aria-selected',String(option.selected));item.title=option.textContent;options.append(item);}if(!options.children.length)options.append(node('p','Совпадений нет','note'));}
   function open(){++menuEpoch;menuMotion?.cancel();search.value='';render();menu.hidden=false;menu.showPopover();place();trigger.setAttribute('aria-expanded','true');if(!matchMedia('(prefers-reduced-motion: reduce)').matches)menuMotion=menu.animate([{opacity:0,transform:'translateY(-6px)'},{opacity:1,transform:'translateY(0)'}],{duration:180,easing:'cubic-bezier(.2,.8,.2,1)'});search.focus();}
   search.addEventListener('input',e=>{e.stopPropagation();render();});
   trigger.onclick=()=>trigger.getAttribute('aria-expanded')==='true'?close():open();
   wrap.addEventListener('keydown',e=>{if(e.key==='Escape'){close();trigger.focus();}if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();if(menu.hidden){open();return;}const items=[...options.querySelectorAll('button')];const i=items.indexOf(document.activeElement);items[(i+(e.key==='ArrowDown'?1:-1)+items.length)%items.length]?.focus();}});
   document.addEventListener('click',e=>{if(!wrap.contains(e.target))close();});
   wrap.addEventListener('focusout',e=>{if(!wrap.contains(e.relatedTarget))close();});
   new MutationObserver(sync).observe(select,{childList:true,subtree:true,attributes:true});select.addEventListener('input',sync);select.addEventListener('change',sync);select.addEventListener('invalid',e=>{e.preventDefault();trigger.focus();open();});select.form?.addEventListener('reset',()=>setTimeout(()=>{sync();close();},0));sync();
   const selectValue=Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype,'value');Object.defineProperty(select,'value',{get(){return selectValue.get.call(this);},set(value){selectValue.set.call(this,value);sync();},configurable:true});

 }
 function editOperatorName(operator,identity){
  if(identity.querySelector('input')){identity.querySelector('input').focus();return;}
  const text=identity.querySelector('.operator-fullname');const input=document.createElement('input');input.value=operator.name;input.maxLength=180;input.setAttribute('aria-label','ФИО оператора');input.className='operator-name-input';text.title=operator.name;text.hidden=true;identity.prepend(input);input.focus();input.select();let saving=false;
  async function save(){if(saving||!input.isConnected)return;if(!input.value.trim()){input.focus();return;}saving=true;input.disabled=true;try{await work('directory.operator',{operatorId:operator.id,centerId:operator.centerId,name:input.value});operator.name=input.value.trim();text.textContent=operator.name;text.title=operator.name;input.remove();text.hidden=false;}catch{input.disabled=false;input.focus();}finally{saving=false;}}
  input.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();save();}if(e.key==='Escape'){input.onblur=null;input.remove();text.hidden=false;}};input.onblur=save;
 }
 function inlineCenter(center=null,article=null){if(!center){editDirectory('center');return;}
  const host=document.getElementById('native-centers');const existing=host.parentElement.querySelector('.center-inline-editor');if(existing){existing.elements.name.focus();return;}
  const form=node('form',undefined,'center-inline-editor');form.innerHTML='<label>Название колл-центра<input name="name" required maxlength="120"></label><label>Адрес<input name="address" required maxlength="240"></label><p class="directory-error" role="alert"></p><div class="form-actions"><button type="button" class="page-action">Отмена</button><button type="submit" class="page-action">Сохранить</button></div>';
  form.elements.name.value=center?.name||'';form.elements.address.value=center?.address||'';
  host.before(form);
  if(!host.querySelector('.directory-center'))loadDirectory().catch(e=>notify(e.message,true));
  function cancel(){form.remove();}
  form.querySelector('[type=button]').onclick=cancel;form.onkeydown=e=>{if(e.key==='Escape')cancel();};
  form.onsubmit=async e=>{e.preventDefault();const submit=form.querySelector('[type=submit]');try{const result=await work('directory.center',{centerId:center?.id||'',name:form.elements.name.value,address:form.elements.address.value},submit);selectedDirectoryCenter=result.centerId||center?.id||'';form.remove();await loadDirectory();}catch(error){form.querySelector('.directory-error').textContent=error.message;}};
  form.scrollIntoView({behavior:matchMedia('(prefers-reduced-motion: reduce)').matches?'instant':'smooth',block:'nearest'});form.elements.name.focus({preventScroll:true});form.elements.name.select();
 }
 function deleteCenter(center){
  const modal=document.createElement('dialog');modal.className='center-delete-dialog';
  const title=node('h2','Удалить колл-центр?'),text=node('p','Будут удалены «'+center.name+'» и все его операторы из справочника. История звонков сохранится.');const actions=node('div',undefined,'form-actions');modal.append(title,text,actions);
  const cancel=button('Отмена',()=>modal.close());const next=button('Продолжить',()=>{title.textContent='Подтвердите удаление';next.remove();const label=node('label','Введите точное название: '+center.name);const input=document.createElement('input');input.autocomplete='off';label.append(input);actions.before(label);const error=node('p',undefined,'directory-error');actions.before(error);const remove=button('Удалить навсегда',async()=>{remove.disabled=true;try{await work('directory.deleteCenter',{centerId:center.id,confirmation:input.value});modal.close();await loadDirectory();}catch(e){error.textContent=e.message;remove.disabled=input.value!==center.name;}},'page-action center-delete');remove.disabled=true;input.oninput=()=>remove.disabled=input.value!==center.name;actions.append(remove);input.focus();});actions.append(cancel,next);modal.addEventListener('close',()=>modal.remove());document.body.append(modal);modal.showModal();
 }
 function editDirectory(kind,value={}){
  const modal=document.createElement('dialog');modal.className='directory-editor';
  const form=node('form');form.innerHTML='<h2></h2><label>Название / ФИО<input name="name" required maxlength="180"></label>'+(kind==='center'?'<label>Адрес<input name="address" required maxlength="240"></label>':'')+'<p role="alert" class="directory-error"></p><div class="form-actions"><button type="button" class="page-action">Отмена</button><button type="submit" class="solid">Сохранить</button></div>';
  if(kind==='operator'){const idLabel=node('label','ID оператора (необязательно)');const idInput=document.createElement('input');idInput.name='accountingId';idInput.maxLength=120;idInput.placeholder='Например, OP-1042';idInput.value=value.accountingId||'';idLabel.append(idInput);form.elements.name.closest('label').after(idLabel);}
  form.querySelector('h2').textContent=(value.id?'Изменить ':'Добавить ')+(kind==='center'?'колл-центр':'оператора');
  form.elements.name.value=value.name||'';
  if(kind==='center'){form.elements.name.maxLength=120;form.elements.address.value=value.address||'';}
  const assignedCenter=value.centerId||selectedDirectoryCenter;
  let closing=false;async function closeEditor(){if(closing)return;closing=true;if(!matchMedia('(prefers-reduced-motion: reduce)').matches)await modal.animate([{opacity:1,transform:'translateY(0) scale(1)'},{opacity:0,transform:'translateY(6px) scale(.98)'}],{duration:150,easing:'ease-in',fill:'forwards'}).finished;modal.close();}
  modal.addEventListener('cancel',e=>{e.preventDefault();closeEditor();});
  form.querySelector('[type=button]').onclick=closeEditor;
  form.onsubmit=async e=>{e.preventDefault();const b=form.querySelector('[type=submit]');try{await work(kind==='center'?'directory.center':'directory.operator',kind==='center'?{centerId:value.id||'',name:form.elements.name.value,address:form.elements.address.value}:{operatorId:value.id||'',centerId:assignedCenter,name:form.elements.name.value,accountingId:form.elements.accountingId.value},b);await closeEditor();await loadDirectory();}catch(e){form.querySelector('.directory-error').textContent=e.message;}};
  modal.append(form);document.body.append(modal);modal.addEventListener('close',()=>modal.remove());modal.showModal();form.elements.name.focus();
 }
 if(native){
  const storageSide=document.querySelector('[data-side=storage]');if(storageSide)storageSide.replaceChildren(node('h2','Справочники'),node('p','Колл-центры, операторы и версии регламентов сохраняются на этом компьютере.','note'));
  const column=document.querySelector('.center-column'),heading=column.querySelector('.bar');
  column.replaceChildren(heading);
  const list=node('div');list.id='native-centers';column.append(list);
  loadDirectory().catch(e=>notify(e.message,true));
 }

 let regulationPool=[],selectedLibraryRegulation="";
 async function loadRegulations(){
  regulationPool=await request('regulations.list');
  const previous=importRegulationField.value||localStorage.getItem('sky-native-regulation')||'';
  importRegulationField.replaceChildren(new Option('Выберите сохранённый регламент',''));
  regulationPool.filter(r=>!r.archived).forEach(r=>importRegulationField.add(new Option(r.name+' · версия '+r.version,r.id)));
  if(regulationPool.some(r=>r.id===previous&&!r.archived))importRegulationField.value=previous;
  importRegulationField.onchange=()=>localStorage.setItem('sky-native-regulation',importRegulationField.value);
  const list=document.getElementById('native-regulations');if(!list)return;const existingPanel=list.querySelector('.regulation-unified');const existingTabsKey=existingPanel?.dataset.tabsKey;list.closest('.regulation-library').hidden=false;list.replaceChildren();
  if(!regulationPool.length){const empty=node('article',undefined,'regulation-document-card regulation-unified');const header=node('div',undefined,'center-switch-header');header.append(node('h3','Выберите регламент'),button('Добавить',()=>openRegulationImport(),'page-action'));empty.append(header);list.append(empty);}
  if(!regulationPool.some(r=>r.id===selectedLibraryRegulation))selectedLibraryRegulation=regulationPool[0]?.id||'';
  if(regulationPool.length){const bar=node('div',undefined,'center-tabs-bar regulation-tabs-bar');const header=node('div',undefined,'center-switch-header');header.append(node('h3','Выберите регламент'),button('+ Добавить',()=>openRegulationImport(),'page-action'));const tabs=node('div',undefined,'center-tabs');for(const r of regulationPool){const tab=button(r.name+' · v'+r.version+(r.archived?' · Архив':''),()=>{selectedLibraryRegulation=r.id;loadRegulations().catch(e=>notify(e.message,true));},'page-action center-tab');tab.dataset.regulationId=r.id;tab.setAttribute('aria-pressed',String(r.id===selectedLibraryRegulation));const name=node('span',tab.textContent);tab.innerHTML='<svg width=16 height=16 viewBox="0 0 24 24" fill=none stroke=currentColor stroke-width=1.6 stroke-linecap=round stroke-linejoin=round aria-hidden=true><path d="M6 3h12v18H6zM9 7h6m-6 4h6m-6 4h4"/></svg>';tab.append(name);tabs.append(tab);}bar.append(header,tabs);list.append(bar);}
  regulationPool.filter(r=>r.id===selectedLibraryRegulation).forEach(r=>{
    const row=node('article',undefined,'saved-connection'),info=node('div');info.append(node('h3',r.name),node('p','Версия '+r.version+' · '+new Date(r.created).toLocaleString('ru-RU')+(r.archived?' · Архив':''),'note'));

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
    row.classList.add('regulation-document-card');
    const documentIcon=node('div',undefined,'regulation-document-icon');documentIcon.innerHTML='<svg width="26" height="30" viewBox="0 0 24 28" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M5 2h9l5 5v18H5zM14 2v6h5M8 13h8M8 17h8M8 21h5"/></svg>';
    row.classList.add("regulation-unified");const content=node('div',undefined,'regulation-current-content');content.append(info,actions);row.append(content);const bar=list.querySelector('.regulation-tabs-bar');if(bar)row.prepend(bar);
    const tabsKey=regulationPool.map(item=>item.id+':'+item.name+':'+item.archived).join('|');row.dataset.tabsKey=tabsKey;
    if(existingPanel&&existingTabsKey===tabsKey){existingPanel.querySelector('.regulation-current-content')?.remove();existingPanel.append(content);existingPanel.querySelectorAll('[data-regulation-id]').forEach(tab=>tab.setAttribute('aria-pressed',String(tab.dataset.regulationId===selectedLibraryRegulation)));list.replaceChildren(existingPanel);}else list.append(row);
    if(!matchMedia('(prefers-reduced-motion: reduce)').matches)content.animate([{opacity:0,transform:'translateY(6px)'},{opacity:1,transform:'translateY(0)'}],{duration:220,easing:'ease-out'});
  });
 }
 if(native){
  const library=document.querySelector('.regulation-library');
  const heading=library.querySelector('.illustrated-heading');
  library.replaceChildren(heading,node('p','Локальный импорт TXT, DOCX и PDF с текстовым слоем. До 10 МБ, 200 страниц PDF и 200 000 символов. OCR не выполняется.','note'));
  const form=node('form',undefined,'native-regulation-form');form.innerHTML='<label>Название регламента<input name="title" placeholder="По умолчанию — имя файла"></label><label>Кодировка TXT<select name="encoding"><option value="utf-8">UTF-8</option><option value="windows-1251">Windows-1251</option></select></label><button type="submit" class="page-action">Импортировать документ</button>';
  const importButton=form.querySelector('[type=submit]');importButton.classList.add('regulation-import-button');
  importButton.innerHTML='<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path class="upload-arrow" d="M12 16V3m-4 4 4-4 4 4"/><path d="M4 15v5h16v-5"/></svg><span>Импортировать документ</span>';
  const list=node('div');list.id='native-regulations';library.append(list);
  const importModal=document.createElement('dialog');importModal.className='regulation-import-dialog';importModal.setAttribute('aria-label','Добавить регламенты');const modalHeader=node('div',undefined,'center-switch-header');modalHeader.append(node('h2','Добавить регламенты'),button('Отменить',()=>importModal.close()));importModal.append(modalHeader,form);document.body.append(importModal);form.hidden=false;
  library.querySelector(':scope>.note')?.remove();
  const picker=document.createElement('input');picker.type='file';picker.accept='.txt,.docx,.pdf';picker.multiple=true;picker.hidden=true;const fileNames=node('div',undefined,'regulation-file-names');let pendingRules=[];
  const drop=button('',()=>picker.click(),'operator-dropzone regulation-dropzone');drop.innerHTML='<svg width="36" height="36" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path class="upload-arrow" d="M12 16V3m-4 4 4-4 4 4"/><path d="M4 15v5h16v-5"/></svg><span>Перетащите регламенты или выберите файлы</span><small>TXT, DOCX, PDF с текстовым слоем · до 10 МБ каждый<br>До 200 страниц и 200 000 символов · без OCR</small>';
  function setRules(files){pendingRules=[...files];fileNames.replaceChildren(...pendingRules.map(f=>node('p',f.name)));form.elements.title.disabled=pendingRules.length>1;}
  picker.onchange=()=>setRules(picker.files);drop.ondragover=e=>{e.preventDefault();drop.classList.add('drag-over');};drop.ondragleave=()=>drop.classList.remove('drag-over');drop.ondrop=e=>{e.preventDefault();drop.classList.remove('drag-over');setRules(e.dataTransfer.files);};form.querySelector('[type=submit]').before(picker,drop,fileNames);
  window.openRegulationImport=()=>{setRules([]);form.elements.title.value='';importModal.showModal();form.elements.title.focus();};

  form.onsubmit=async e=>{e.preventDefault();const b=form.querySelector('[type=submit]');b.disabled=true;try{const result=await request('regulations.import',{name:form.elements.title.value,encoding:form.elements.encoding.value},pendingRules.length?pendingRules:null);if(!result.cancelled){importModal.close();await loadRegulations();}}catch(error){notify(error.message,true);}finally{b.disabled=false;}};
  loadRegulations().catch(e=>notify(e.message,true));
  const references=node('section',undefined,'reference-library');references.append(node('h2','Справочные значения'),node('p','Эталонные условия и цены для проверки звонков. Новая версия применяется с даты добавления; прежнюю версию при замене нужно архивировать.','note'));
  const factForm=node('form',undefined,'reference-form');factForm.innerHTML='<label>Условие / ключ<input name="key" required maxlength="240" placeholder="Тариф X / абонентская плата"></label><label>Правильное значение<input name="value" required maxlength="2000"></label><label>Единица измерения<input name="unit" maxlength="120"></label><button type="submit" class="solid">Добавить версию значения</button>';
  factForm.querySelector('[name=key]').placeholder='Например, абонентская плата';factForm.querySelector('[name=value]').placeholder='500';factForm.querySelector('[name=unit]').placeholder='₽ / месяц';factForm.querySelector('button').textContent='+ Добавить значение';
  const factsList=node('div',undefined,'reference-cards');references.append(factForm,factsList);document.querySelector('.center-column').append(references);
  let selectedReference='';
  const referenceHeader=node('div',undefined,'center-switch-header reference-widget-header');const referenceTitle=references.querySelector('h2');referenceHeader.append(referenceTitle,button('+ Добавить',()=>{referenceModal.showModal();factForm.elements.key.focus();},'page-action'));references.prepend(referenceHeader);factForm.hidden=false;
  const referenceModal=document.createElement('dialog');referenceModal.className='reference-add-dialog';referenceModal.setAttribute('aria-label','Добавить справочное значение');const modalHeading=node('div',undefined,'center-switch-header');modalHeading.append(node('h2','Добавить значение'),button('×',()=>referenceModal.close()));referenceModal.append(modalHeading,factForm);document.body.append(referenceModal);
  let editingReference=null;
  referenceHeader.querySelector('button').onclick=()=>{editingReference=null;factForm.reset();referenceModal.showModal();factForm.elements.key.focus();};
  async function loadReferences(){const facts=await request('references.list');factsList.replaceChildren();for(const fact of facts){const row=node('article',undefined,'reference-list-row');const info=node('div');info.append(node('h3',fact.key),node('p',fact.value+' '+fact.unit,'reference-list-value'),node('small','Версия '+fact.version+(fact.archived?' · Архив':'')));const actions=node('div',undefined,'reference-list-actions');const edit=button('Изменить',()=>{editingReference=fact;for(const name of ['key','value','unit'])factForm.elements[name].value=fact[name];referenceModal.showModal();factForm.elements.key.focus();});const archive=button('Архивировать',async()=>{try{await work('references.archive',{factId:fact.id});await loadReferences();}catch{}});archive.disabled=fact.archived;const remove=button('Удалить',()=>{const modal=document.createElement('dialog');modal.append(node('h2','Удалить значение?'),node('p',fact.key),button('Отмена',()=>modal.close()),button('Удалить',async()=>{try{await work('references.delete',{factId:fact.id});modal.close();await loadReferences();}catch{}}));document.body.append(modal);modal.addEventListener('close',()=>modal.remove());modal.showModal();});actions.append(edit,archive,remove);row.append(info,actions);factsList.append(row);}}
  factForm.onsubmit=async e=>{e.preventDefault();const payload={source:''};for(const name of ['key','value','unit'])payload[name]=factForm.elements[name].value;try{await work('references.add',payload,factForm.querySelector('button'));if(editingReference&&!editingReference.archived)await work('references.archive',{factId:editingReference.id});editingReference=null;factForm.reset();referenceModal.close();await loadReferences();}catch{}};
  loadReferences().catch(e=>notify(e.message,true));

  const activity=node('section',undefined,'activity-journal');
  activity.append(node('h2','Журнал действий'),node('p','Просмотр, выгрузки, изменения справочников и подключений. События подключений хранятся с настройками. Журнал доступен только для чтения в интерфейсе; его защита зависит от прав Windows.','note'));
  const activityList=node('div');activityList.id='activity-log';activity.append(activityList);
  const logsPage=document.querySelector('[data-screen=logs]');const logsLayout=node('div',undefined,'logs-workspace');const importJournal=node('section',undefined,'import-journal-panel');const importHeading=logsPage.querySelector('.illustrated-heading')||logsPage.querySelector('h1');if(importHeading)importJournal.append(importHeading);for(const el of [...logsPage.children])if(el!==logsLayout)importJournal.append(el);
  const activityHeading=activity.querySelector('h2');const art=node('div',undefined,'page-art');art.setAttribute('aria-hidden','true');art.innerHTML='<svg viewBox="0 0 98 90" fill="none" xmlns="http://www.w3.org/2000/svg"><g stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M29 16h30l11 11v46H29zM59 16v13h11M38 39h22M38 49h22M38 59h14"/><path d="M21 28v39" stroke="var(--page-art-accent)"/></g></svg>';const activityTitleRow=node('div',undefined,'illustrated-heading');activityTitleRow.append(art,activityHeading);activity.prepend(activityTitleRow);logsLayout.append(importJournal,activity);logsPage.append(logsLayout);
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

 const connectionsButton=document.getElementById('go-connections');if(connectionsButton)connectionsButton.innerHTML='<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="3" width="18" height="7" rx="2"/><rect x="3" y="14" width="18" height="7" rx="2"/><path d="M7 6.5h.01M7 17.5h.01M12 7h5m-5 10h5"/></svg><span>Настроить подключения</span>';
 document.getElementById('go-connections')?.addEventListener('click',()=>show('settings'));
 const importAssignments=new Map();
 const importSidePanel=node('section',undefined,'import-operator-panel');const importLabel=node('label','Операторы');const operatorSearch=document.createElement('input');operatorSearch.type='search';operatorSearch.placeholder='Оператор или колл-центр…';operatorSearch.setAttribute('aria-label','Поиск операторов для импорта');const operatorList=node('div',undefined,'import-operator-list');importLabel.append(operatorSearch);importSidePanel.append(importLabel,operatorList);
 const importCards=node('div',undefined,'import-assignment-cards');realImport.prepend(importSidePanel);jobForm.after(importCards);
 realImport.querySelector(':scope>h2')?.remove();realImport.querySelector(':scope>.note')?.remove();
 jobForm.elements.person.closest('label').hidden=true;jobForm.elements.person.required=false;
 let draggedImportOperator=null;
 function renderImportOperators(){operatorList.replaceChildren();const query=operatorSearch.value.trim().toLocaleLowerCase();for(const operator of directoryData.operators.filter(o=>!o.archived&&directoryData.centers.some(c=>c.id===o.centerId&&!c.archived)&&(o.name+' '+(directoryData.centers.find(c=>c.id===o.centerId)?.name||'')).toLocaleLowerCase().includes(query))){const center=directoryData.centers.find(c=>c.id===operator.centerId);const row=button('',()=>addImportOperator(operator),'import-operator-choice');row.disabled=importAssignments.has(operator.id);row.setAttribute('aria-label','Добавить '+operator.name);const label=node('span',undefined,'import-choice-identity');label.append(node('span',operator.name),node('small',center?.name||''));const mark=node('span',undefined,'import-choice-mark');mark.innerHTML='<svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="'+(row.disabled?'m5 12 4 4L19 6':'M12 5v14M5 12h14')+'"/></svg>';row.append(mark,label);row.draggable=!row.disabled;row.ondragstart=e=>{draggedImportOperator=operator;e.dataTransfer.setData('application/x-sky-operator',operator.id);e.dataTransfer.effectAllowed='copy';row.classList.add('operator-dragging');importCards.classList.add('operator-drop-ready');};row.ondragend=()=>{draggedImportOperator=null;row.classList.remove('operator-dragging');importCards.classList.remove('operator-drop-ready');};operatorList.append(row);}}
 importCards.ondragover=e=>{if(!draggedImportOperator)return;e.preventDefault();e.dataTransfer.dropEffect='copy';};importCards.ondrop=e=>{if(!draggedImportOperator)return;e.preventDefault();addImportOperator(draggedImportOperator);importCards.classList.remove('operator-drop-ready');};
 function fitImportList(){operatorList.style.height='auto';}
 addEventListener('resize',fitImportList);new ResizeObserver(fitImportList).observe(importSidePanel);requestAnimationFrame(fitImportList);
 operatorSearch.oninput=renderImportOperators;
 function addImportOperator(operator){if(importAssignments.has(operator.id))return;const center=directoryData.centers.find(c=>c.id===operator.centerId);const card=node('section',undefined,'import-assignment');const entry={operator,files:[],card};importAssignments.set(operator.id,entry);
 const heading=node('div',undefined,'import-assignment-heading');const remove=button('',async()=>{remove.disabled=true;if(!matchMedia('(prefers-reduced-motion: reduce)').matches)await card.animate([{opacity:1,transform:'scale(1)'},{opacity:0,transform:'scale(.96) translateY(6px)'}],{duration:160,easing:'ease-in',fill:'forwards'}).finished;importAssignments.delete(operator.id);card.remove();renderImportOperators();},'page-action import-remove');remove.setAttribute('aria-label','Убрать '+operator.name+' из импорта');remove.title='Убрать из импорта';remove.innerHTML='<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" aria-hidden="true"><path d="m6 6 12 12M18 6 6 18"/></svg>';heading.append(node('h3',operator.name),remove);
 card.append(heading,node('p',(center?.name||'')+' · '+(center?.address||''),'note'));
 const picker=document.createElement('input');picker.type='file';picker.multiple=true;picker.accept='.mp3,.wav,.m4a,.ogg,.flac';picker.hidden=true;
 const drop=button('',()=>picker.click(),'operator-dropzone');drop.innerHTML='<svg width="42" height="42" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path class="upload-arrow" d="M12 16V3m-4 4 4-4 4 4"/><path d="M3 15v5a1 1 0 0 0 1 1h16a1 1 0 0 0 1-1v-5"/></svg><span>Перетащите записи или выберите файлы</span><small>MP3, WAV, M4A, OGG, FLAC · до 24 МБ каждый</small>';
 const files=node('ul',undefined,'assignment-files');files.hidden=true;const area=node('div',undefined,'assignment-upload-area');const footer=node('div',undefined,'assignment-import-footer');const addFiles=button('',()=>picker.click(),'page-action assignment-add-files');addFiles.innerHTML='<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 16V3m-4 4 4-4 4 4M3 15v6h18v-6"/></svg><span>Импорт</span>';footer.append(addFiles);area.append(drop,files);
 function accept(incoming){for(const file of incoming){if(!/\.(mp3|wav|m4a|ogg|flac)$/i.test(file.name)||file.size===0||file.size>24*1024*1024){notify('Неподдерживаемый или слишком большой файл: '+file.name,true);continue;}if(!entry.files.some(f=>f.name===file.name&&f.size===file.size&&f.lastModified===file.lastModified))entry.files.push(file);}renderFiles();}
 function renderFiles(){drop.hidden=entry.files.length>0;files.hidden=!entry.files.length;files.replaceChildren();for(const file of entry.files){const row=node('li');row.append(node('span',file.name),button('×',()=>{entry.files=entry.files.filter(f=>f!==file);renderFiles();}));row.lastChild.setAttribute('aria-label','Убрать '+file.name);files.append(row);}}
 picker.onchange=()=>{accept([...picker.files]);picker.value='';};drop.ondragover=e=>{e.preventDefault();drop.classList.add('drag-over');};drop.ondragleave=()=>drop.classList.remove('drag-over');drop.ondrop=e=>{e.preventDefault();drop.classList.remove('drag-over');accept([...e.dataTransfer.files]);};area.ondragover=e=>{e.preventDefault();area.classList.add('drag-over');};area.ondragleave=()=>area.classList.remove('drag-over');area.ondrop=e=>{e.preventDefault();e.stopPropagation();area.classList.remove('drag-over');accept([...e.dataTransfer.files]);};card.append(picker,area,footer);importCards.append(card);if(!matchMedia('(prefers-reduced-motion: reduce)').matches)card.animate([{opacity:0,transform:'translateY(10px) scale(.98)'},{opacity:1,transform:'translateY(0) scale(1)'}],{duration:240,easing:'ease-out'});renderImportOperators();}
 jobForm.onsubmit=async e=>{e.preventDefault();const b=startProcessing;const status=document.getElementById('native-job-status');const entries=[...importAssignments.values()].filter(v=>v.files.length);if(!entries.length){status.textContent='Добавьте оператора и выберите записи.';return;}b.disabled=true;let queued=0;try{for(const entry of entries){const batch=[...entry.files];status.textContent='Добавление: '+entry.operator.name;const result=await request('jobs.submit',{audio:document.getElementById('active-audio').value,dialog:document.getElementById('active-dialog').value,operatorId:entry.operator.id,basis:'Ручной импорт записей пользователем из локальных файлов',callDate:'',regulationId:importRegulationField.value,externalId:''},batch);queued+=Number(result.queued||0);if(!result.cancelled){importAssignments.delete(entry.operator.id);entry.card.remove();}status.textContent=result.message;}renderImportOperators();if(queued>0){bucket='';filterBar.reset();document.getElementById('q').value='';listPage=1;show('calls');}await loadJobs();}catch(e){status.textContent=e.message;}finally{b.disabled=false;}};
 const detailPanel=node('article',undefined,'native-call-detail');detailPanel.hidden=true;document.querySelector('[data-screen=calls]').append(detailPanel);
 const stateNames={queued:'В очереди',transcribing:'Распознавание',analyzing:'Анализ',ready:'Готово к проверке',error:'Ошибка',interrupted:'Прервано',cancelled:'Отменено','needs-analysis':'Нужен повторный анализ'};
 function stateIcon(state){
  const paths={queued:'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18M12 7v5l3 2',transcribing:'M4 10v4m4-7v10m4-13v16m4-13v10m4-7v4',analyzing:'M4 4v16h16M8 15v-4m5 4V7m5 8v-5',ready:'M9 4H6a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2h-3M9 3h6v4H9zM8 14l3 3 5-6',error:'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18M12 7v6m0 4h.01',interrupted:'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18M9 8v8m6-8v8',cancelled:'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18m-3 6 6 6m0-6-6 6','needs-analysis':'M20 10a8 8 0 1 0-2 8M20 4v6h-6'};
  const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');svg.setAttribute('viewBox','0 0 24 24');svg.setAttribute('aria-hidden','true');svg.classList.add('call-state-icon');const path=document.createElementNS(svg.namespaceURI,'path');path.setAttribute('d',paths[state]||'M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18M12 11v6m0-10h.01');svg.append(path);return svg;
 }

 function markSpeakers(job){
  const original=job.originalTranscript||job.transcript,lines=original.replaceAll(String.fromCharCode(13),'').split(String.fromCharCode(10));
  let roles={};try{roles=JSON.parse(job.transcriptReview||'{}').roles||{};}catch{}
  const modal=document.createElement('dialog');modal.className='speaker-editor';
  modal.innerHTML='<h2>Участники разговора</h2><p class="note">Назначайте роли после прослушивания аудио. Текст реплик не редактируется. Сохранение создаёт новую версию; исходная расшифровка и прошлый анализ остаются в истории.</p><div class="speaker-lines"></div><div class="speaker-pagination"></div><form><label>Основание разметки<textarea name="reason" required rows="2" placeholder="Как установлено авторство реплик"></textarea></label><p class="speaker-error" role="alert"></p><div class="form-actions"><button type="button" class="page-action">Отмена</button><button type="submit" class="solid">Сохранить новую версию</button></div></form>';
  const previewAudio=document.createElement('audio');previewAudio.controls=true;previewAudio.className='call-audio';previewAudio.src='https://audio.skyinsight.example/'+encodeURIComponent(job.file);modal.querySelector('h2').after(previewAudio);document.querySelector('.native-call-detail audio')?.pause();
  const host=modal.querySelector('.speaker-lines'),pagination=modal.querySelector('.speaker-pagination'),form=modal.querySelector('form');let page=0;
  let speakerSegments=[];try{speakerSegments=JSON.parse(job.segments||'[]');}catch{}
  const knownSpeakers=[...new Set(speakerSegments.map(s=>s.speaker).filter(s=>s&&s!=='не определён'))];
  if(knownSpeakers.length&&speakerSegments.length===lines.length){
   const group=node('div',undefined,'speaker-group-roles');
   for(const speaker of knownSpeakers){
    const label=node('label','Участник '+speaker),select=document.createElement('select');
    select.append(new Option('Назначить роль всем репликам',''),new Option('Оператор','оператор'),new Option('Клиент','клиент'));
    select.setAttribute('aria-label','Роль участника '+speaker);
    select.onchange=()=>{if(!select.value)return;for(let i=0;i<speakerSegments.length;i++)if(speakerSegments[i].speaker===speaker)roles[i]=select.value;render();};
    label.append(select);group.append(label);
   }
   host.before(group);
  }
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
  let closing=false;async function closeEditor(){if(closing)return;closing=true;if(!matchMedia('(prefers-reduced-motion: reduce)').matches)await modal.animate([{opacity:1,transform:'translateY(0) scale(1)'},{opacity:0,transform:'translateY(6px) scale(.98)'}],{duration:150,easing:'ease-in',fill:'forwards'}).finished;modal.close();}
  modal.addEventListener('cancel',e=>{e.preventDefault();closeEditor();});
  form.querySelector('[type=button]').onclick=closeEditor;
  form.onsubmit=async e=>{e.preventDefault();try{await work('jobs.markTranscript',{jobId:job.id,roles,reason:form.elements.reason.value},form.querySelector('[type=submit]'));modal.close();await loadJobs();}catch(e){modal.querySelector('.speaker-error').textContent=e.message;}};
  modal.addEventListener('close',()=>{previewAudio.pause();previewAudio.removeAttribute('src');previewAudio.load();modal.remove();});document.body.append(modal);render();modal.showModal();
 }
 function deleteCheck(job){
  const modal=document.createElement('dialog');modal.className='directory-editor delete-check-dialog';let stage=1;const title=node('h2','Удалить проверку?'),description=node('p',job.person+' · '+job.title,'note'),warning=node('p','Будут удалены проверка, её версии и локальная копия аудио. Ранее выгруженные файлы останутся.','note'),actions=node('div',undefined,'form-actions'),cancel=button('Отмена',()=>modal.close()),confirm=button('Продолжить',async()=>{if(stage===1){stage=2;title.textContent='Подтвердите удаление';warning.textContent='Окончательно удалить эту проверку и аудиозапись? Действие нельзя отменить.';confirm.textContent='Удалить проверку';return;}confirm.disabled=true;try{await work('jobs.delete',{jobId:job.id,confirmedTwice:true});selectedJobIds.delete(job.id);modal.close();await loadJobs();loadImportLogs().catch(()=>{});}catch{confirm.disabled=false;}});confirm.className='page-action danger-action';actions.append(cancel,confirm);modal.append(title,description,warning,actions);modal.addEventListener('close',()=>modal.remove());document.body.append(modal);modal.showModal();cancel.focus();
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
  if(!job.trial&&job.transcript&&!['queued','transcribing','analyzing'].includes(job.state))detailPanel.append(button('Разметить участников',()=>markSpeakers(job)));
  const facts=node('p',stateNames[job.state]+' · '+job.audio.name+' → '+job.dialog.name,'call-facts');detailPanel.append(facts);if(!job.trial)detailPanel.append(button('Сохранить PDF',async()=>{try{await work('jobs.pdf',{jobId:job.id});}catch{}}));if(job.trial)detailPanel.append(node('p','Пробная проверка не входит в сводку и отчёты.','note'));
  if(job.error)detailPanel.append(node('p',job.error,'connection-notice'));
  const cols=node('div',undefined,'cols analysis-workspace'),left=node('section',undefined,'analysis-transcript-panel'),right=node('section',undefined,'analysis-results-panel');left.append(node('h2','Расшифровка'),node('p',job.transcript||'Текст появится после распознавания.','transcript-text'));
  right.append(node('h2','Анализ ИИ'));

  if(job.analysis){try{
   const result=JSON.parse(job.analysis);if(result.textRoleMarkup?.parts){const roles=node('details',undefined,'text-role-proposals');roles.append(node('summary','Предварительные роли по тексту'),node('p','Это смысловая разметка нейросетью, а не подтверждённые голоса. Исходная расшифровка сохранена.','analysis-warning'));for(const part of result.textRoleMarkup.parts){const labels={operator:'Предположительно оператор',customer:'Предположительно клиент',unknown:'Роль не определена'};const row=node('div',undefined,'text-role-part');row.append(node('strong',(labels[part.roleSuggestion]||labels.unknown)+' · '+part.id),node('p',part.text),node('small',part.reason||''));roles.append(row);}left.append(roles);}if(result.wireVersion)right.append(node('p','Анализ по ID реплик. Неопределённое авторство и неподтверждённая полнота не считаются нарушениями.','analysis-warning'));
   const addEvidence=(host,items)=>{for(const item of Array.isArray(items)?items:typeof items==='string'?[{quote:items}]:[]){
    const quote=typeof item==='string'?item:item.quote;if(!quote)continue;
    const label=(item.utteranceId?item.utteranceId+' · ':'')+quote;
    if(Number.isFinite(item.startSeconds)&&audio){const at=item.startSeconds;const b=button(Math.floor(at/60)+':'+String(Math.floor(at%60)).padStart(2,'0')+' · '+label,()=>{audio.currentTime=at;audio.focus();},'evidence-link');host.append(b);}
    else host.append(node('p',label,'note'));
   }};
   right.append(node('h3',result.clientStatus||result.outcome),node('p',modelAssessment(result),'model-assessment'),node('p',result.summary||result.reason||''));
   if(result.clientStatus){const status=node('section',undefined,'client-status-result');status.append(node('strong','Статус клиента'),node('p',result.clientStatusReason||''));if(result.clientStatusCode!=='UNKNOWN'&&!result.clientStatusConfirmed)status.append(node('small','Авторство требует проверки','note'));addEvidence(status,result.clientStatusEvidence);right.append(status);}
   if(Array.isArray(result.operatorFlags)){
    const flags=node('section',undefined,'operator-flags-result');flags.append(node('h3','Флаги оператора'));
    if(!result.operatorFlags.length)flags.append(node('p','По доступным данным флаги не обнаружены.','note'));
    for(const flag of result.operatorFlags){const item=node('details',undefined,'operator-flag');item.dataset.status=flag.status;item.append(node('summary',flag.label+' · '+(flag.status==='FLAGGED'?'Обнаружен':'Требует проверки')),node('p',flag.explanation));for(const limit of flag.limitations||[])item.append(node('small',limit,'note'));if(flag.regulationQuote)item.append(node('p','Регламент: '+flag.regulationQuote,'note'));addEvidence(item,flag.evidence);flags.append(item);}right.append(flags);
   }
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
    if(!job.trial&&job.state==='ready'&&check.id)row.append(button('Исправить оценку',()=>{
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
  const evidence=node('details');evidence.append(node('summary','Параметры и основание обработки'),node('p',job.basis),node('p','Регламент: '+(job.regulationName||'')+' · версия '+(job.regulationVersion||'—')),node('p',job.regulation),node('p','Версия расшифровки: '+(job.transcriptVersion||1)),node('p','Модели: '+job.audio.model+' / '+job.dialog.model));detailPanel.append(evidence);
  
 if(!job.trial&&job.state==='ready'){
  const review=node('form',undefined,'call-review');review.innerHTML='<h2>Решение руководителя</h2><p class="note">Сохраняется отдельно от исходного ответа модели.</p><label>Исход<select name="outcome"><option>Клиент согласился</option><option>Клиент ушёл</option><option>Требует проверки</option><option>Недостаточно данных</option></select></label><label class="call-filter-check">Уход к конкуренту<input name="conflict" type="checkbox"></label><p class="note">Признак ставится только вместе с исходом «Клиент ушёл», если клиент ушёл или собирается уйти к конкуренту. Другой отказ, пауза, недовольство и технический дефект звука признак не ставят. Основание — реплики разговора, не текст вводных фраз. Цитату из расшифровки возьмите в кавычки «».</p><label>Основание<textarea name="reason" rows="3" required placeholder="Цитата клиента в «кавычках» и что исправлено"></textarea></label><button class="solid" type="submit">Сохранить правку</button>';
  const model=readJson(job.analysis),saved=readJson(job.review);
  for(const label of ['Согласился','Не заинтересован','Думает','Просит перезвонить','Ушёл к конкуренту','Отказ из-за цены','Отказ из-за срока','Уже обслуживается','Не тот человек','Негатив к компании','Не определён'])review.elements.outcome.append(new Option(label,label));
  review.elements.outcome.value=saved.outcome||model.clientStatus||model.outcome||'Требует проверки';
  review.elements.reason.value=saved.reason||'';
  if(options.draft&&options.draft.id===job.id){review.elements.outcome.value=options.draft.outcome;review.elements.reason.value=options.draft.reason;review.dataset.conflictWanted=options.draft.wanted?'1':'0';}
  else review.dataset.conflictWanted=(Object.prototype.hasOwnProperty.call(saved,'conflict')?saved.conflict===true:model.conflict===true)?'1':'0';
  const syncConflict=()=>{const allowed=['Клиент ушёл','Ушёл к конкуренту'].includes(review.elements.outcome.value);review.elements.conflict.disabled=!allowed;review.elements.conflict.checked=allowed&&review.dataset.conflictWanted==='1';};
  review.elements.conflict.addEventListener('change',()=>{if(!review.elements.conflict.disabled)review.dataset.conflictWanted=review.elements.conflict.checked?'1':'0';});
  review.elements.outcome.addEventListener('change',syncConflict);syncConflict();
  const reviewTitle=review.querySelector('h2');review.classList.add('supervisor-review');const reviewHeader=node('div',undefined,'supervisor-review-header');reviewTitle.before(reviewHeader);const reviewIcon=node('span');reviewIcon.innerHTML='<svg width="23" height="23" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3 4 6v6c0 5 8 9 8 9s8-4 8-9V6zM8 12l3 3 5-6"/></svg>';reviewHeader.append(reviewIcon,reviewTitle);
 const outcomeField=review.elements.outcome.closest('label'),conflictField=review.elements.conflict.closest('label');const reviewFields=node('div',undefined,'supervisor-review-fields');reviewHeader.after(reviewFields);reviewFields.append(outcomeField,conflictField);
 for(const note of review.querySelectorAll(':scope>.note'))note.remove();
 review.elements.reason.rows=2;
 const saveReview=review.querySelector('[type=submit]');const reviewFooter=node('div',undefined,'supervisor-review-footer');saveReview.before(reviewFooter);reviewFooter.append(saveReview);saveReview.innerHTML='<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m5 12 4 4L19 6"/></svg><span>Сохранить решение</span>';
 review.elements.conflict.addEventListener('change',()=>{if(!matchMedia('(prefers-reduced-motion: reduce)').matches)conflictField.animate([{opacity:.5},{opacity:1}],{duration:180});});
 review.onsubmit=async e=>{e.preventDefault();try{await work('jobs.correct',{jobId:job.id,outcome:review.elements.outcome.value,reason:review.elements.reason.value,conflict:['Клиент ушёл','Ушёл к конкуренту'].includes(review.elements.outcome.value)&&review.elements.conflict.checked});await loadJobs();}catch{}};detailPanel.append(review);
 }
 if(!job.trial&&job.transcript&&job.state!=='queued'&&job.state!=='transcribing'&&job.state!=='analyzing'){
  const firstReport=!job.analysis;
  const action=node('div',undefined,'reanalysis-actions'),select=document.createElement('select');select.setAttribute('aria-label','Модель повторного анализа');
  pool.filter(c=>c.kind==='dialog'&&c.enabled&&c.approved&&c.verified).forEach(c=>select.add(new Option(c.name+' · '+c.model,c.id)));
  const regulationSelect=document.createElement('select');regulationSelect.setAttribute('aria-label','Регламент повторного анализа');regulationSelect.add(new Option('Исходная версия регламента',''));regulationPool.filter(r=>!r.archived).forEach(r=>regulationSelect.add(new Option(r.name+' · версия '+r.version,r.id)));
  action.append(select,regulationSelect,button(firstReport?'Сформировать отчёт':'Повторный анализ',async()=>{try{await work('jobs.reanalyze',{jobId:job.id,dialogId:select.value,regulationId:regulationSelect.value});await loadJobs();}catch{}}));
  detailPanel.append(node('h2',firstReport?'Отчёт по расшифровке':'Другой анализ без повторного распознавания'),action);
 }
 if(!job.trial){const versions=node('details');versions.append(node('summary','История версий'));versions.ontoggle=async()=>{if(!versions.open||versions.dataset.loaded)return;try{const items=await request('jobs.versions',{jobId:job.id});items.forEach(item=>{const row=node('div',undefined,'version-export-row');row.append(node('p',new Date(item.created).toLocaleString('ru-RU')+' · '+item.job.dialog.name+' · '+item.job.dialog.model+(item.job.review?' · с ручной правкой':''),'note'),button('Экспорт этой версии',()=>exportReport([job.id],{[job.id]:item.versionId})));versions.append(row);});versions.dataset.loaded='true';}catch(e){notify(e.message,true);}};detailPanel.append(versions);}
 for(const [panel,path] of [[left,'M5 4h14v16H5zM8 8h8m-8 4h8m-8 4h5'],[right,'M4 19V5m0 14h16M8 15v-4m5 4V7m5 8v-6']]){const title=panel.querySelector('h2');if(title){const icon=document.createElementNS('http://www.w3.org/2000/svg','svg');icon.setAttribute('viewBox','0 0 24 24');icon.setAttribute('aria-hidden','true');icon.innerHTML='<path d="'+path+'"/>';title.prepend(icon);}const content=node('div',undefined,'analysis-panel-content');for(const el of [...panel.children])if(el!==title)content.append(el);panel.append(content);}
 const hero=node('header',undefined,'analysis-hero');const metadata=node('div',undefined,'analysis-metadata');const tools=node('div',undefined,'analysis-tools');
 for(const child of [...detailPanel.children]){if(child===cols)break;if(child.tagName==='BUTTON'){if(child.textContent.includes('Все звонки')){child.classList.add('analysis-back');child.innerHTML='<svg width=18 height=18 viewBox="0 0 24 24" fill=none stroke=currentColor stroke-width=1.7 stroke-linecap=round stroke-linejoin=round aria-hidden=true><path d="M19 12H5m6-6-6 6 6 6"/></svg><span>Все звонки</span>';hero.append(child);}else if(child.textContent==='Разметить участников'){const heading=left.querySelector('h2');const header=node('div',undefined,'transcript-panel-header');heading.before(header);header.append(heading,child);child.classList.add('transcript-speakers-button');}else tools.append(child);}else if(child.tagName==='H1'){hero.append(child);}else if(child.classList.contains('call-facts')){child.classList.add('analysis-processing-status');hero.append(child);}else if(child.tagName==='AUDIO'){child.classList.add('analysis-player');hero.append(child);}else if(child.classList.contains('note')){metadata.append(child);}else hero.append(child);}
 const pdfButton=[...tools.querySelectorAll('button')].find(button=>button.textContent==='Сохранить PDF');
 if(pdfButton){let header=left.querySelector('.transcript-panel-header');if(!header){const heading=left.querySelector('h2');header=node('div',undefined,'transcript-panel-header');heading.before(header);header.append(heading);}const actions=node('div',undefined,'transcript-panel-actions');for(const control of [...header.querySelectorAll('button')])actions.append(control);pdfButton.classList.add('transcript-pdf-button');actions.append(pdfButton);header.append(actions);}

 const heading=hero.querySelector('h1');if(heading)heading.after(metadata);hero.append(tools);detailPanel.prepend(hero);
 const returnButton=hero.querySelector('.analysis-back');if(returnButton){const returnBar=node('nav',undefined,'analysis-return-bar');returnBar.setAttribute('aria-label','Возврат к списку звонков');returnBar.append(returnButton);hero.before(returnBar);}
 const reanalysis=detailPanel.querySelector('.reanalysis-actions');if(reanalysis){const heading=reanalysis.previousElementSibling;const panel=node('section',undefined,'analysis-rerun-panel');if(heading?.tagName==='H2')panel.append(heading);panel.append(reanalysis);hero.after(panel);}

 if(audio){audio.controls=false;audio.hidden=true;const player=node('div',undefined,'insight-player');const play=button('',async()=>{if(audio.paused){try{await audio.play();}catch(e){notify('Не удалось воспроизвести запись',true);}}else audio.pause();},'player-play');const clock=node('span','0:00 / 0:00','player-clock');const seek=document.createElement('input');seek.type='range';seek.min=0;seek.max=100;seek.step=.1;seek.value=0;seek.setAttribute('aria-label','Позиция воспроизведения');const volume=document.createElement('input');volume.type='range';volume.min=0;volume.max=1;volume.step=.05;volume.value=audio.volume;volume.setAttribute('aria-label','Громкость');volume.className='player-volume';const mute=button('',()=>{audio.muted=!audio.muted;updatePlayer();},'player-mute');const time=value=>{if(!Number.isFinite(value))return '0:00';return Math.floor(value/60)+':'+String(Math.floor(value%60)).padStart(2,'0');};function updatePlayer(){play.setAttribute('aria-label',audio.paused?'Воспроизвести':'Пауза');play.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true">'+(audio.paused?'<path d="m9 5 11 7-11 7z"/>':'<path d="M8 5v14M16 5v14"/>')+'</svg>';clock.textContent=time(audio.currentTime)+' / '+time(audio.duration);seek.value=audio.duration?audio.currentTime/audio.duration*100:0;mute.setAttribute('aria-label',audio.muted?'Включить звук':'Выключить звук');mute.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 9h4l5-4v14l-5-4H4zM17 8q6 4 0 8"/>'+(audio.muted?'<path d="m3 3 18 18"/>':'')+'</svg>';}
 seek.oninput=()=>{if(Number.isFinite(audio.duration))audio.currentTime=Number(seek.value)/100*audio.duration;};volume.oninput=()=>{audio.volume=Number(volume.value);audio.muted=false;updatePlayer();};for(const name of ['timeupdate','loadedmetadata','play','pause','ended','volumechange'])audio.addEventListener(name,updatePlayer);player.append(play,clock,seek,mute,volume);audio.after(player);updatePlayer();}

 if(['queued','transcribing','analyzing'].includes(job.state))detailPanel.append(button('Остановить обработку',async()=>{try{await work('jobs.cancel',{jobId:job.id});await loadJobs();}catch{}}));
 if(job.state==='error'||job.state==='interrupted'||job.state==='cancelled')detailPanel.append(button('Повторить обработку',async()=>{try{await work('jobs.retry',{jobId:job.id});await loadJobs();}catch{}}));
 }
 function renderSummaryPeople(){
  const people=document.getElementById('stats-people');if(!people||typeof statsRecords==='undefined')return;
  const names=new Map(statsRecords.map(r=>[r.id,r.name]));
  for(const operator of directoryData.operators.filter(o=>!o.archived&&directoryData.centers.some(c=>c.id===o.centerId&&!c.archived)))names.set('native-'+operator.id,operator.name);
  const query=(document.getElementById('summary-operator-search')?.value||'').trim().toLocaleLowerCase();people.replaceChildren();
  for(const [id,name] of [...names].filter(([id,name])=>typeof name==='string'&&name.trim()).sort((a,b)=>a[1].localeCompare(b[1],'ru'))){statsNames[id]=name;if(!name.toLocaleLowerCase().includes(query))continue;const row=button('',()=>{toggleStatsPerson(id);},'sub summary-operator-option');row.dataset.person=id;row.setAttribute('aria-current',String(statsPeople.has(id)));row.append(node('span',name));const check=node('span',undefined,'summary-person-check');check.innerHTML='<svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m5 12 4 4L19 6"/></svg>';row.append(check);people.append(row);}
 }
 function renderImportLogs(stats){const host=document.getElementById('import-logs');if(!host)return;host.replaceChildren();for(const job of [...(stats||[])].sort((a,b)=>String(b.created).localeCompare(String(a.created)))){const row=node('article',undefined,'structured-row');row.append(node('strong',job.title+' · '+(stateNames[job.state]||job.state)),node('small',new Date(job.created).toLocaleString('ru-RU')+' · '+job.name));if(job.error)row.append(node('p',job.error,'analysis-warning'));host.append(row);}if(!host.childElementCount)host.append(node('p','Импортированных записей пока нет.','empty-description'));}
 async function loadImportLogs(){const result=await request('jobs.page',{page:1,pageSize:50});renderImportLogs(result.stats||[]);}
 function syncStatistics(stats){
  if(typeof statsRecords==='undefined'||!Array.isArray(stats))return;
  statsRecords.splice(0,statsRecords.length,...stats);
  stats.forEach(row=>{statsNames[row.id]=row.name;});
  renderSummaryPeople();
  if(typeof renderStats==='function')renderStats();
  const caption=document.getElementById('stats-caption');if(caption)caption.textContent=caption.textContent.replace('демонстрационные данные','локальная история');
  const badge=document.querySelector('[data-screen=summary] .pill');if(badge)badge.textContent='Локальные данные';

 }


 async function exportReport(fixedIds=null,versions={}){
  const modal=document.createElement('dialog');modal.className='report-export-dialog export-workspace';
  modal.innerHTML='<header class="export-header"><div><h2>Экспорт в Excel</h2><p class="note">Выберите записи и сохраните таблицу</p></div><button type="button" class="export-close page-action">Отмена</button></header><div class="export-layout"><form class="export-filters"><h3>Фильтры</h3><div class="export-period"><label>С<input name="from" type="date"></label><label>По<input name="to" type="date"></label></div><label>Статус проверки<select name="bucket"><option value="">Все проверки</option><option value="queued">В очереди</option><option value="transcribing">Распознавание</option><option value="analyzing">Анализ</option><option value="needs-analysis">Ожидает анализа</option><option value="ready">Готово</option><option value="errors">Ошибки и отмены</option></select></label><label>Статус клиента<select name="clientStatus"></select></label><label>Теги оператора<select name="operatorTag"></select></label><label>Оператор<select name="person"></select></label><button type="reset" class="page-action">Сбросить фильтры</button></form><section class="export-records"><div class="export-selection-bar"><label class="export-select-all"><input type="checkbox">Выбрать всё</label><span class="export-count note" aria-live="polite"></span></div><div class="export-table-scroll"><table class="export-table"><thead><tr><th>Статус проверки</th><th>Оператор</th><th>Запись</th><th>Длительность</th><th>Дата проверки</th><th>Статус клиента</th><th>Теги оператора</th><th>Выбор</th></tr></thead><tbody></tbody></table><p class="export-empty" hidden></p></div></section></div><footer class="export-footer"><p class="export-status" role="status"></p><button type="button" class="solid export-save">Сохранить как…</button></footer>';
  const form=modal.querySelector('form'),body=modal.querySelector('tbody'),selectAll=modal.querySelector('.export-select-all input'),counter=modal.querySelector('.export-count'),save=modal.querySelector('.export-save'),cancel=modal.querySelector('.export-close'),status=modal.querySelector('.export-status'),empty=modal.querySelector('.export-empty');
  const selected=new Set(fixedIds||[]);let rows=[],busy=false,loading=false,generation=0,closed=false,loadTimer;
  for(const key of ['clientStatus','operatorTag','person']){const source=filterBar?.elements[key];if(source)for(const option of source.options)form.elements[key].append(new Option(option.text,option.value));else form.elements[key].append(new Option('Все',''));}
  function update(){const count=rows.filter(r=>selected.has(r.id)).length;selectAll.checked=rows.length>0&&count===rows.length;selectAll.indeterminate=count>0&&count<rows.length;selectAll.disabled=busy||loading||!rows.length;counter.textContent='Записей: '+rows.length+' · выбрано: '+selected.size;save.disabled=busy||loading||!selected.size;form.inert=busy;modal.querySelector(".export-table-scroll").inert=busy;cancel.textContent=busy?'Отменить экспорт':'Отмена';}
  function render(){body.replaceChildren();for(const job of rows){const tr=document.createElement('tr');tr.dataset.selected=String(selected.has(job.id));for(const value of [stateNames[job.state]||job.state,job.person,job.title,job.duration?Math.floor(job.duration/60)+':'+String(Math.floor(job.duration%60)).padStart(2,'0'):'—',jobWhen(job),job.outcome||'Не определён'])tr.append(node('td',value));const tags=node('td');const wrap=node('div',undefined,'operator-tags');for(const item of job.operatorTags||[]){const tag=node('span',item.label,'operator-tag');tag.dataset.status=item.status;tag.title=item.status==='FLAGGED'?'Обнаружен':'Требует проверки';wrap.append(tag);}tags.append(wrap.childElementCount?wrap:node('span','—'));tr.append(tags);const cell=node('td'),check=document.createElement('input');check.type='checkbox';check.checked=selected.has(job.id);check.setAttribute('aria-label','Выбрать '+job.person+' · '+job.title);check.onchange=()=>{check.checked?selected.add(job.id):selected.delete(job.id);tr.dataset.selected=String(check.checked);update();};cell.append(check);tr.append(cell);body.append(tr);}empty.hidden=rows.length>0;empty.textContent='По этим фильтрам записей нет.';update();}
  async function load(){const current=++generation;loading=true;status.textContent='Загрузка записей…';update();try{const query={page:1,pageSize:50,from:form.elements.from.value,to:form.elements.to.value,bucket:form.elements.bucket.value,clientStatus:form.elements.clientStatus.value,operatorTag:form.elements.operatorTag.value,person:form.elements.person.value};if(query.from&&query.to&&query.from>query.to){rows=[];render();empty.textContent='Дата «с» позже даты «по».';return;}let collected=[];if(fixedIds){for(const id of fixedIds){const job=await request('jobs.get',{jobId:id});const result=readJson(job.analysis);collected.push({...job,outcome:result.clientStatus||result.outcome,operatorTags:result.operatorFlags||[]});}}else{let page=await request('jobs.page',query);collected.push(...page.items);for(let index=2;collected.length<page.total;index++){if(current!==generation||closed)return;const next=await request('jobs.page',{...query,page:index});if(!next.items.length)break;collected.push(...next.items);}}if(current!==generation||closed)return;rows=collected;render();status.textContent=fixedIds?'Экспорт выбранной версии из истории.':'Путь и имя файла выбираются после нажатия «Сохранить как…».';}catch(e){if(current===generation&&!closed)status.textContent=e.message;}finally{if(current===generation&&!closed){loading=false;update();}}}
  form.onsubmit=e=>e.preventDefault();form.onchange=()=>{clearTimeout(loadTimer);loadTimer=setTimeout(load,120);};form.onreset=()=>setTimeout(load,0);selectAll.onchange=()=>{if(selectAll.checked)for(const row of rows)selected.add(row.id);else selected.clear();render();};
  save.onclick=async()=>{if(busy||!selected.size)return;busy=true;update();status.textContent='Выберите имя файла и папку сохранения…';try{const result=await request('jobs.xlsx',{jobIds:[...selected],versions});if(!result.cancelled){notify(result.message||'Таблица сохранена');modal.close();}else status.textContent='Сохранение отменено. Выбор записей сохранён.';}catch(e){status.textContent=e.message;}finally{busy=false;if(!closed)update();}};
  cancel.onclick=async()=>{if(busy){await request('jobs.exportCancel');status.textContent='Останавливаем экспорт…';}else modal.close();};modal.addEventListener('cancel',e=>{if(busy){e.preventDefault();cancel.click();}});modal.addEventListener('close',()=>{closed=true;generation++;clearTimeout(loadTimer);modal.remove();});document.body.append(modal);if(fixedIds)form.hidden=true;modal.showModal();for(const input of form.querySelectorAll('input[type=date]'))enhanceDate(input);for(const select of form.querySelectorAll('select'))enhanceSelect(select);await load();
 }
 function fillFilterOptions(operators,topics){
  if(!filterBar)return;
  const person=filterBar.elements.person.value;
  filterBar.elements.person.replaceChildren(new Option('Все операторы',''));
  const names=[...new Set([...(operators||[]),...directoryData.operators.filter(o=>!o.archived&&directoryData.centers.some(c=>c.id===o.centerId&&!c.archived)).map(o=>o.name)])].filter(name=>typeof name==='string'&&name.trim()).sort((a,b)=>a.localeCompare(b,'ru'));
  names.forEach(name=>filterBar.elements.person.add(new Option(name,name)));
  if([...filterBar.elements.person.options].some(option=>option.value===person))filterBar.elements.person.value=person;
 }
 function listQuery(){return {page:listPage,pageSize:listPageSize,from:filterBar?.elements.from.value||'',to:filterBar?.elements.to.value||'',person:filterBar?.elements.person.value||'',topic:'',violation:!!filterBar?.elements.violation.checked,clientStatus:filterBar?.elements.clientStatus?.value||'',operatorTag:filterBar?.elements.operatorTag?.value||'',bucket,query:document.getElementById('q').value.trim().toLowerCase()};}
 const knownListIds=new Set();let listHasLoaded=false;
 let renderedListQuery=null;
 let listTimer,listGeneration=0;function reloadList(){listPage=1;clearTimeout(listTimer);listTimer=setTimeout(()=>loadJobs().catch(e=>notify(e.message,true)),200);}
 async function loadJobs(){
  if(!native)return;const generation=++listGeneration;const pagerBusy=document.querySelector('.call-pager');if(pagerBusy)pagerBusy.querySelectorAll('button').forEach(button=>button.disabled=true);const query=listQuery(),queryKey=JSON.stringify(query);const result=await request('jobs.page',query);if(generation!==listGeneration)return;const animateFilter=renderedListQuery!==null&&renderedListQuery!==queryKey;renderedListQuery=queryKey;listPage=result.page||1;jobs=result.items||[];filteredIds=result.ids||[];allJobIds=result.allIds||[];fillFilterOptions(result.operators,result.topics);renderImportLogs(result.stats);try{syncStatistics(result.stats);}catch(e){console.warn("Statistics refresh failed",e);}
  const tbody=document.querySelector('.call-table tbody');tbody.replaceChildren();
  for(const job of jobs){
   const tr=document.createElement('tr');
   const stateCell=node('td',undefined,'call-state-cell');const stateLabel=node('span',undefined,'call-state-label');stateLabel.dataset.state=job.state;stateLabel.append(stateIcon(job.state),node('span',stateNames[job.state]||job.state));stateCell.append(stateLabel);tr.append(stateCell);
   for(const value of [job.person,job.title,job.duration?Math.floor(job.duration/60)+':'+String(Math.floor(job.duration%60)).padStart(2,'0'):'—',jobWhen(job),job.outcome||'Не определён'])tr.append(node('td',value));
   if(!job.callDate)tr.children[4].title='Показана дата добавления: дата звонка не указана';
   const tagsCell=node('td',undefined,'operator-tags-cell'),tags=node('div',undefined,'operator-tags');
   for(const item of job.operatorTags||[]){const tag=node('span',item.label,'operator-tag');tag.dataset.status=item.status;tag.title=item.label+' · '+(item.status==='FLAGGED'?'Обнаружен':'Требует проверки');tag.setAttribute('aria-label',tag.title);tags.append(tag);}
   if(tags.childElementCount)tagsCell.append(tags);else tagsCell.append(node('span','—','note'));tr.append(tagsCell);
   tr.append(node('td',job.conflict?'Уход к конкуренту':'—'));
   if(job.file&&!job.duration&&!durationPending.has(job.id)){durationPending.add(job.id);const metadata=new Audio();metadata.preload='metadata';metadata.onloadedmetadata=()=>{if(Number.isFinite(metadata.duration))request('jobs.duration',{jobId:job.id,duration:metadata.duration}).catch(()=>{});metadata.removeAttribute('src');metadata.load();};metadata.src='https://audio.skyinsight.example/'+encodeURIComponent(job.file);}
   const td=document.createElement('td');const open=button('',()=>openJob(job,{record:true}),'call-open-log');open.title='Открыть разбор звонка';open.setAttribute('aria-label','Открыть разбор звонка: '+job.title);open.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><path class="log-paper" d="M6 3h9l4 4v14H6zM15 3v5h4"/><path class="log-lines" d="M9 12h7m-7 4h5"/></svg>';td.className='call-row-actions';const remove=button('',()=>deleteCheck(job),'call-delete-check');remove.title='Удалить проверку';remove.setAttribute('aria-label','Удалить проверку: '+job.title);remove.disabled=['queued','transcribing','analyzing'].includes(job.state);remove.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h16M9 7V4h6v3M6 7l1 14h10l1-14M10 11v6m4-6v6"/></svg>';td.append(open,remove);tr.append(td);tr.dataset.jobId=job.id;if(listHasLoaded&&!knownListIds.has(job.id)&&!matchMedia('(prefers-reduced-motion: reduce)').matches)tr.classList.add('new-check-row');tbody.append(tr);
  }
  for(const id of allJobIds)knownListIds.add(id);listHasLoaded=true;
  if(animateFilter&&!matchMedia('(prefers-reduced-motion: reduce)').matches){
   [...tbody.rows].forEach((row,index)=>row.animate([{opacity:0,transform:'translateY(7px)'},{opacity:1,transform:'translateY(0)'}],{duration:220,delay:Math.min(index,7)*18,easing:'cubic-bezier(.2,.8,.2,1)',fill:'backwards'}));
  }
  const from=filterBar?.elements.from.value||'',to=filterBar?.elements.to.value||'';
  const empty=document.querySelector('.call-journal>.empty-description');
  if(empty){empty.textContent=result.inverted||from&&to&&from>to?'Дата «с» позже даты «по». Поменяйте границы периода.':'По выбранным фильтрам звонков нет. Измените дату, оператора, тему, поиск или снимите фильтр статуса и нарушения.';empty.hidden=result.total>0;}
  const caption=document.querySelector('.call-journal .calls-summary-row>.note, .call-journal>.note');
  const start=result.total?((result.page-1)*result.pageSize)+1:0,end=result.total?start+jobs.length-1:0;
  const known=result.allIds||[];if(caption)caption.textContent=!known.length?'Записей пока нет. Откройте импорт, выберите подключения и загрузите первый звонок.':!result.total?(result.inverted?'Дата «с» позже даты «по». Поменяйте границы периода.':'По выбранным фильтрам звонков нет. Измените дату, оператора, тему, поиск или снимите фильтр статуса и нарушения.'):result.total===known.length&&jobs.length===result.total?'Записей: '+result.total+' · локальная история':'Показано: '+start+'–'+end+' из '+result.total;
  const pager=document.querySelector('.call-pager');
  if(pager){pager.hidden=result.total<=result.pageSize;pager.querySelector('[data-page=back]').disabled=result.page<=1;pager.querySelector('[data-page=next]').disabled=result.page*result.pageSize>=result.total;pager.querySelector('span').textContent=result.total?start+'–'+end+' из '+result.total:'';}
  const counts={'':(result.allIds||[]).length,ready:result.ready||0,listen:result.listen||0,errors:result.errors||0,conflict:result.conflict||0};for(const state of ['queued','transcribing','analyzing','needs-analysis'])counts[state]=(result.stats||[]).filter(job=>job.state===state).length;
  document.querySelectorAll('[data-bucket-btn]').forEach(b=>{const count=b.querySelector('.count');if(count)count.textContent=counts[b.dataset.bucketBtn]||0;});
  if(detail){const draft=reviewDraft(),previous=cardStamp(detail);try{const current=await request('jobs.get',{jobId:detail.id});if(cardStamp(current)===previous)detail=current;else openJob(current,{draft,loaded:true});}catch{}}
 }
 if(native){
  document.getElementById('upload').onclick=()=>show('import');
  filterBar=node('form',undefined,'call-filters');
  filterBar.innerHTML='<label>С<input name="from" type="date"></label><label>По<input name="to" type="date"></label><label>Оператор<select name="person"><option value="">Все операторы</option></select></label><label class="call-filter-check">Нарушения<input name="violation" type="checkbox"></label><button type="button" class="page-action">Сбросить фильтр</button>';
  const callSide=document.querySelector('[data-side=calls]');
  const filterHeading=node('h2','Фильтры','sidebar-filter-heading');
  callSide.append(filterHeading,filterBar);
  filterBar.setAttribute('aria-label','Фильтры звонков');
  filterBar.onsubmit=e=>e.preventDefault();
  const exportButton=button('',()=>exportReport(),'page-action calls-export');
  exportButton.innerHTML='<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M14 3H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9zM14 3v6h6"/><path d="M8 12h8v6H8zM8 15h8m-4-3v6"/></svg><span>Экспорт в XLSX</span>';
  const toolbar=node('div',undefined,'calls-toolbar');toolbar.append(exportButton);
  const journalCaption=document.querySelector('.call-journal .calls-summary-row>.note, .call-journal>.note');const journalSummary=node('div',undefined,'calls-summary-row');journalCaption.before(journalSummary);journalSummary.append(journalCaption,toolbar);const journalHeader=node('div',undefined,'calls-page-header');const journalHeading=document.querySelector('.call-journal>.illustrated-heading, .call-journal>h1');journalHeading.before(journalHeader);journalHeader.append(journalHeading,journalSummary);document.querySelector('.call-journal').classList.add('calls-redesigned');
  filterBar.addEventListener('input',reloadList);
  filterBar.querySelector('button').onclick=()=>{filterBar.reset();document.getElementById('q').value='';bucket='';document.querySelectorAll('[data-bucket-btn]').forEach(b=>b.setAttribute('aria-pressed','false'));reloadList();};
  // Preserve native selects as the form state; constrain the visible menus to their fields.
  for(const select of [...filterBar.querySelectorAll('select'),importRegulationField])enhanceSelect(select);
  document.getElementById('q').addEventListener('input',reloadList);
  document.querySelectorAll('[data-bucket-btn]').forEach(b=>b.addEventListener('click',()=>{bucket=b.getAttribute('aria-pressed')==='true'?b.dataset.bucketBtn:'';reloadList();}));
  const pager=node('div',undefined,'call-pager');const step=delta=>{const current=document.querySelector('.call-pager');const control=current?.querySelector(delta<0?'[data-page=back]':'[data-page=next]');if(!control||control.disabled)return;listPage+=delta;current.querySelectorAll('button').forEach(item=>item.disabled=true);loadJobs().catch(e=>notify(e.message,true));};const back=button('Назад',()=>step(-1),'page-action');back.dataset.page='back';const next=button('Далее',()=>step(1),'page-action');next.dataset.page='next';pager.append(back,node('span',''),next);document.querySelector('.call-table-scroll').after(pager);
  const statuses=node('div',undefined,'sidebar-statuses');
  const statusLabel=node('label','Статус проверки'),statusSelect=document.createElement('select');statusSelect.name='bucket';
  for(const [value,label] of [['','Все проверки'],['queued','В очереди'],['transcribing','Распознавание'],['analyzing','Анализ'],['ready','Готово'],['needs-analysis','Ожидает анализа'],['errors','Ошибки и отмены']])statusSelect.append(new Option(label,value));
  statusSelect.value=bucket;statusSelect.addEventListener('input',()=>{bucket=statusSelect.value;});statusLabel.append(statusSelect);statuses.append(statusLabel);
  callSide.querySelector('.label')?.remove();callSide.querySelectorAll('[data-bucket-btn]').forEach(item=>item.remove());
  const violationField=filterBar.elements.violation.closest('label');violationField.hidden=true;
  filterBar.prepend(statuses);filterBar.addEventListener('reset',()=>{bucket='';});
  document.getElementById('q').closest('.search').hidden=true;
  callSide.prepend(document.getElementById('upload'),filterHeading,filterBar);callSide.scrollTop=0;
  const tagGroup=node('fieldset',undefined,'sidebar-classification');const tagLabel=node('label','Теги оператора'),tagSelect=document.createElement('select');tagSelect.name='operatorTag';tagSelect.append(new Option('Все теги',''));for(const [code,label] of Object.entries({INFORMAL_COMMUNICATION:'Неформальное общение',WRONG_PRICE:'Неправильная цена',SERVICE_NOT_OFFERED:'Услуга не предложена',NO_INTRODUCTION:'Оператор не представился',COMPANY_NOT_NAMED:'Компания не названа',CLIENT_QUESTION_SKIPPED:'Вопрос клиента пропущен',WRONG_TERMS:'Неверные условия',PRESSURE:'Давление на клиента',NO_NEXT_STEP:'Следующий шаг не назван',OTHER_PERSON_DATA:'Чужие данные',INTERRUPTS:'Перебивает клиента',REFUSAL_IGNORED:'Не выслушал отказ',NO_ALTERNATIVE:'Не предложил альтернативу',UNSUPPORTED_PROMISE:'Обещал то, чего нет в регламенте',NO_DEADLINE:'Не назвал срок',AGREEMENT_NOT_CONFIRMED:'Не подтвердил договорённость',CALLBACK_NOT_RECORDED:'Не записал перезвон',WRONG_ADDRESS_TIME:'Ошибочный адрес или время',OTHER_PROMOTION:'Назвал чужую акцию',NO_GOODBYE:'Завершил звонок без прощания'}))tagSelect.append(new Option(label,code));tagLabel.append(tagSelect);tagGroup.append(tagLabel);
  const clientGroup=node('fieldset',undefined,'sidebar-classification');const clientLabel=node('label','Статус клиента'),clientSelect=document.createElement('select');clientSelect.name='clientStatus';clientSelect.append(new Option('Все статусы',''));for(const label of ['Согласился','Не заинтересован','Думает','Просит перезвонить','Ушёл к конкуренту','Отказ из-за цены','Отказ из-за срока','Уже обслуживается','Не тот человек','Негатив к компании','Не определён'])clientSelect.append(new Option(label,label));clientLabel.append(clientSelect);clientGroup.append(clientLabel);filterBar.querySelector('.page-action').before(tagGroup,clientGroup);tagSelect.onchange=reloadList;clientSelect.onchange=reloadList;for(const select of [statusSelect,tagSelect,clientSelect])enhanceSelect(select);

  // The upload action follows the complete filter block and compact search.

  document.querySelectorAll('[data-side=calls] [data-open]').forEach(b=>b.hidden=true);
  document.querySelectorAll('[data-call]').forEach(a=>a.hidden=true);
  document.getElementById('stats-from').value=new Date().toLocaleDateString('en-CA');document.getElementById('stats-to').value=new Date().toLocaleDateString('en-CA');
  const oldRenderStats=renderStats;renderStats=function(){oldRenderStats();const caption=document.getElementById('stats-caption');caption.textContent=caption.textContent.replace('демонстрационные данные','локальная история');document.querySelectorAll('#stats-metrics small').forEach(el=>el.textContent=el.textContent.replace('в обработке','не завершено'));};
  const importSide=document.querySelector('[data-side=import]');if(importSide){importSide.replaceChildren(node('h2','Новая обработка'),node('p','1. Настройте и проверьте подключения.','note'),node('p','2. Укажите оператора и регламент.','note'),node('p','3. Выберите файлы для отправки.','note'));}
  async function loadBackups(){const backups=await request('jobs.backups');const list=document.querySelector('[data-screen=history] .structured-list');list.replaceChildren();if(!backups.length){list.append(node('p','Резервных копий базы пока нет. Создайте первую копию перед изменением данных.','empty-description'));return;}backups.forEach(item=>{const row=node('article',undefined,'structured-row');row.append(node('h2',item.name),node('p',new Date(item.created).toLocaleString('ru-RU')+' · '+Math.ceil(item.bytes/1024)+' КБ','note'));list.append(row);});}
  const originalShow=show;
  show=function(id){detail=null;detailPanel.hidden=true;originalShow(id);if(id==='settings')refresh().catch(e=>notify(e.message,true));if(id==='logs'){loadActivity().catch(e=>notify(e.message,true));loadImportLogs().catch(e=>notify(e.message,true));}if(id==='calls'){document.querySelectorAll('[data-call]').forEach(a=>a.hidden=true);loadJobs().catch(e=>notify(e.message,true));}if(id==='history')loadBackups().catch(e=>notify(e.message,true));if(id==='storage'){loadRegulations().catch(e=>notify(e.message,true));loadActivity().catch(e=>notify(e.message,true));loadDirectory().catch(e=>notify(e.message,true));}if(id==='import'){document.getElementById('import-draft').hidden=true;document.getElementById('import-progress').hidden=true;}};
  const reports=document.querySelector('[data-screen=reports]');reports.querySelector('.hint').textContent='XLSX содержит текущие результаты и параметры; JSON сохраняет полный текст. PDF доступен в карточке звонка.';reports.append(button('Экспорт в Excel',()=>exportReport()));reports.append(button('Экспортировать результаты JSON',async()=>{try{await work('jobs.export');}catch{}}));
  const history=document.querySelector('[data-screen=history]');history.querySelector('.hint').textContent='Архив содержит согласованный снимок SQLite и оригиналы аудио. Ключи не включаются.';history.append(button('Восстановить из архива',async()=>{try{await work('jobs.restore');await loadJobs();await loadBackups();await loadActivity();}catch{}}));history.append(button('Создать резервную копию',async()=>{try{const r=await work('jobs.backup');const p=node('p',r.name+' · '+r.message,'note');history.append(p);loadBackups().catch(()=>{});await loadActivity();}catch{}}));
 }
 // Informational sidebars should not reserve a full-height column.
 for(const id of ['import','settings','reports','history','storage']){
  const pane=document.querySelector('[data-side="'+id+'"]');
  const screen=document.querySelector('[data-screen="'+id+'"]');
  if(!pane||!screen)continue;
  const notes=[...pane.querySelectorAll('p')].filter(p=>!p.hidden);
  if(!notes.length)continue;
  const help=node('div',undefined,'page-inline-help');
  for(const note of notes)help.append(note);
  const heading=screen.querySelector('.illustrated-heading')||screen.querySelector('h1');
  if(id==='settings')continue;
  if(id==='storage')continue;else if(heading){const header=heading.closest('.bar,.settings-heading');(header||heading).after(help);}else screen.prepend(help);
 }

 const summarySide=document.querySelector('[data-side=summary]');
 if(summarySide){summarySide.querySelectorAll(':scope>.hint').forEach(note=>note.remove());const people=document.getElementById('stats-people');const section=node('section',undefined,'summary-operators');const label=node('label','Операторы','summary-operators-label');const search=document.createElement('input');search.id='summary-operator-search';search.type='search';search.placeholder='Найти оператора…';search.setAttribute('aria-label','Поиск оператора в сводке');label.append(search);people.before(section);section.append(label,people);search.oninput=renderSummaryPeople;renderSummaryPeople();}
 // Shared themed date picker; native inputs retain ISO values for forms and filters.
 function enhanceDate(input){if(input.dataset.customDate)return;input.dataset.customDate='true';
  const wrap=node('div',undefined,'custom-date');input.after(wrap);wrap.append(input);input.hidden=true;
  const trigger=button('',()=>{},'custom-date-trigger');trigger.setAttribute('aria-haspopup','dialog');trigger.setAttribute('aria-expanded','false');trigger.setAttribute('aria-label',input.closest('label')?.firstChild?.textContent?.trim()||'Выбрать дату');
  const caption=document.createElement('input');caption.type='text';caption.className='date-manual-input';caption.placeholder='дд.мм.гггг';caption.inputMode='numeric';caption.maxLength=10;caption.setAttribute('aria-label',trigger.getAttribute('aria-label'));wrap.append(caption);const glyph=node('span');glyph.innerHTML='<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="5" width="18" height="16" rx="3"/><path d="M7 3v4m10-4v4M3 10h18M7 14h2m4 0h2m-8 3h2"/></svg>';trigger.append(glyph);
  const popup=node('div',undefined,'date-calendar');popup.setAttribute('popover','auto');popup.setAttribute('role','dialog');popup.setAttribute('aria-label','Выбор даты');
  const header=node('div',undefined,'calendar-header'),title=node('span');title.setAttribute('aria-live','polite');const prev=button('‹',()=>changeMonth(-1)),next=button('›',()=>changeMonth(1));prev.setAttribute('aria-label','Предыдущий месяц');next.setAttribute('aria-label','Следующий месяц');prev.innerHTML='<svg class="calendar-arrow calendar-arrow-prev" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M19 12H5m6-6-6 6 6 6"/></svg>';next.innerHTML='<svg class="calendar-arrow calendar-arrow-next" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M5 12h14m-6-6 6 6-6 6"/></svg>';header.append(prev,title,next);
  const week=node('div',undefined,'calendar-week');for(const day of ['Пн','Вт','Ср','Чт','Пт','Сб','Вс'])week.append(node('span',day));
  const grid=node('div',undefined,'calendar-grid');grid.setAttribute('role','group');grid.setAttribute('aria-label','Дни месяца');const footer=node('div',undefined,'calendar-footer');footer.append(button('Очистить',()=>choose('')),button('Сегодня',()=>choose(iso(new Date()))));popup.append(header,week,grid,footer);wrap.append(trigger,popup);
  let month=new Date(),focusDay=null;
  function iso(d){return d.getFullYear()+'-'+String(d.getMonth()+1).padStart(2,'0')+'-'+String(d.getDate()).padStart(2,'0');}
  function parse(v){return v?new Date(v+'T12:00:00'):new Date();}
  function sync(){caption.value=input.value?input.value.split('-').reverse().join('.'):'';trigger.classList.toggle('has-date',!!input.value);}
  function commitManual(){const raw=caption.value.trim();if(!raw){choose('');return;}const match=raw.match(/^(\d{2})\.(\d{2})\.(\d{4})$/);if(!match){caption.setCustomValidity('Введите дату в формате дд.мм.гггг');caption.reportValidity();return;}const value=match[3]+'-'+match[2]+'-'+match[1];const date=new Date(value+'T12:00:00');if(isNaN(date)||iso(date)!==value||(input.min&&value<input.min)||(input.max&&value>input.max)){caption.setCustomValidity('Укажите существующую дату в допустимом диапазоне');caption.reportValidity();return;}caption.setCustomValidity('');input.value=value;sync();input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new Event('change',{bubbles:true}));}
  caption.addEventListener('input',()=>caption.setCustomValidity(''));caption.addEventListener('change',commitManual);caption.addEventListener('keydown',e=>{if(e.key==='Enter'){e.preventDefault();commitManual();}if(e.key==='Escape')sync();});
  function choose(value){input.value=value;sync();if(popup.matches(':popover-open'))popup.hidePopover();trigger.focus();input.dispatchEvent(new Event('input',{bubbles:true}));input.dispatchEvent(new Event('change',{bubbles:true}));}
  function place(){const r=trigger.getBoundingClientRect();popup.style.left=Math.max(8,Math.min(r.left,innerWidth-296))+'px';popup.style.top=(innerHeight-r.bottom>popup.offsetHeight+12?r.bottom+7:Math.max(8,r.top-popup.offsetHeight-7))+'px';}
  function render(){title.textContent=month.toLocaleDateString('ru-RU',{month:'long',year:'numeric'});grid.replaceChildren();const first=new Date(month.getFullYear(),month.getMonth(),1,12);const start=new Date(first);start.setDate(1-(first.getDay()+6)%7);for(let i=0;i<42;i++){const d=new Date(start);d.setDate(start.getDate()+i);const value=iso(d);const day=button(String(d.getDate()),()=>choose(value),'calendar-day');day.dataset.date=value;day.setAttribute('aria-label',d.toLocaleDateString('ru-RU',{day:'numeric',month:'long',year:'numeric'}));day.setAttribute('aria-pressed',String(value===input.value));if(d.getMonth()!==month.getMonth())day.classList.add('other-month');if(value===iso(new Date()))day.setAttribute('aria-current','date');day.disabled=!!((input.min&&value<input.min)||(input.max&&value>input.max));day.tabIndex=value===(focusDay||input.value||iso(new Date()))?0:-1;grid.append(day);}}
  function changeMonth(delta){month=new Date(month.getFullYear(),month.getMonth()+delta,1,12);render();place();if(!matchMedia('(prefers-reduced-motion: reduce)').matches)grid.animate([{opacity:.35,transform:'translateX('+(delta>0?8:-8)+'px)'},{opacity:1,transform:'translateX(0)'}],{duration:180,easing:'ease-out'});}
  trigger.onclick=e=>{e.preventDefault();if(popup.matches(':popover-open')){popup.hidePopover();return;}sync();month=parse(input.value);focusDay=input.value||iso(new Date());render();popup.showPopover();place();if(!matchMedia('(prefers-reduced-motion: reduce)').matches)popup.animate([{opacity:0,transform:'translateY(-5px)'},{opacity:1,transform:'translateY(0)'}],{duration:160,easing:'ease-out'});(grid.querySelector('[tabindex="0"]:not(:disabled)')||next).focus();};
  popup.addEventListener('toggle',()=>trigger.setAttribute('aria-expanded',String(popup.matches(':popover-open'))));
  popup.addEventListener('keydown',e=>{if(e.key==='Escape'){popup.hidePopover();trigger.focus();return;}if(!e.target.dataset.date)return;const delta={ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7}[e.key];if(delta){e.preventDefault();const date=parse(e.target.dataset.date);date.setDate(date.getDate()+delta);focusDay=iso(date);month=date;render();grid.querySelector('[data-date="'+focusDay+'"]')?.focus();}});
  input.addEventListener('input',sync);input.addEventListener('change',sync);input.form?.addEventListener('reset',()=>setTimeout(sync,0));
  const valueProperty=Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value');Object.defineProperty(input,'value',{get(){return valueProperty.get.call(this);},set(v){valueProperty.set.call(this,v);sync();},configurable:true});
  window.addEventListener('resize',()=>{if(popup.matches(':popover-open'))place();});document.addEventListener('scroll',()=>{if(popup.matches(':popover-open'))place();},true);sync();
 }
 document.querySelectorAll('input[type=date]').forEach(enhanceDate);
 // Include dynamically created editors, center switchers, transfer and export menus.
 document.querySelectorAll('select').forEach(enhanceSelect);
 new MutationObserver(records=>{for(const record of records)for(const added of record.addedNodes){if(added.nodeType!==1)continue;if(added.matches('select'))enhanceSelect(added);added.querySelectorAll('select').forEach(enhanceSelect);}}).observe(document.body,{childList:true,subtree:true});
 // In-document tab history, including mouse back/forward buttons.
 const showTab=show;let restoringTab=false;
 const initialTab=document.querySelector('[data-screen]:not([hidden])')?.dataset.screen||'calls';
 history.replaceState({...history.state,skyTab:initialTab},'');
 show=function(id){if(!document.querySelector('[data-screen="'+id+'"]'))return;if(!restoringTab&&history.state?.skyTab!==id)history.pushState({skyTab:id},'');showTab(id);playPageEmblems(id);};
 window.addEventListener('popstate',event=>{const id=event.state?.skyTab;if(!id)return;restoringTab=true;try{show(id);}finally{restoringTab=false;}});
 document.addEventListener('mouseup',event=>{if(event.button!==3&&event.button!==4)return;event.preventDefault();event.stopPropagation();if(event.button===3)history.back();else history.forward();},true);
 document.addEventListener('auxclick',event=>{if(event.button===3||event.button===4)event.preventDefault();},true);

 function decoratePageEmblem(art){if(art.dataset.emblem)return;const svg=art.querySelector('svg');if(!svg)return;art.dataset.emblem='true';svg.classList.add('emblem-glyph');for(const circle of [...svg.children])if(circle.tagName.toLowerCase()==='circle')circle.remove();const content=document.createElementNS(svg.namespaceURI,'g');while(svg.firstChild)content.append(svg.firstChild);content.setAttribute('transform','translate(12.25 11.25) scale(.75)');svg.append(content);const ring=document.createElementNS(svg.namespaceURI,'svg');ring.classList.add('emblem-ring');ring.setAttribute('viewBox','0 0 98 90');ring.setAttribute('aria-hidden','true');ring.innerHTML='<circle class="emblem-outline" cx="49" cy="45" r="40"/><circle class="emblem-segment" cx="49" cy="45" r="40"/>';art.prepend(ring);}
 document.querySelectorAll('.page-art').forEach(decoratePageEmblem);
 new MutationObserver(records=>{for(const record of records)for(const el of record.addedNodes){if(el.nodeType!==1)continue;if(el.matches('.page-art'))decoratePageEmblem(el);el.querySelectorAll('.page-art').forEach(decoratePageEmblem);}}).observe(document.body,{childList:true,subtree:true});
 // Startup reads must stay independent of optional settings sections.
 if(native){refresh().catch(e=>notify(e.message,true));loadJobs().catch(e=>notify(e.message,true));loadActivity().catch(e=>notify(e.message,true));}
 if(native){const syncTitleTheme=()=>request('app.theme',{theme:document.documentElement.dataset.theme||'dark'}).catch(()=>{});syncTitleTheme();new MutationObserver(syncTitleTheme).observe(document.documentElement,{attributes:true,attributeFilter:['data-theme']});}

 // Subtle audio waves: 14% intensity, slow motion matching the approved demo.
 const waveCanvas=document.createElement('canvas');waveCanvas.className='app-audio-waves';waveCanvas.setAttribute('aria-hidden','true');document.body.prepend(waveCanvas);
 const waveContext=waveCanvas.getContext('2d');let waveWidth=0,waveHeight=0,waveTime=0,waveLast=0,waveFrame=0;
 const waveReduced=matchMedia('(prefers-reduced-motion: reduce)');
 function resizeWaves(){waveWidth=innerWidth;waveHeight=innerHeight;const ratio=Math.min(devicePixelRatio||1,2);waveCanvas.width=waveWidth*ratio;waveCanvas.height=waveHeight*ratio;waveContext.setTransform(ratio,0,0,ratio,0,0);paintWaves();}
 function paintWaves(){waveContext.clearRect(0,0,waveWidth,waveHeight);const rgb=document.documentElement.dataset.theme==='light'?'83,123,234':'103,232,195';for(let j=0;j<9;j++){waveContext.beginPath();waveContext.strokeStyle='rgba('+rgb+','+(.14*(.45+j*.055))+')';waveContext.lineWidth=.8;for(let x=0;x<=waveWidth+5;x+=5){const y=waveHeight*.53+j*23+Math.sin(x/240+waveTime*.15+j*.23)*65+Math.cos(x/410-waveTime*.1)*35;x?waveContext.lineTo(x,y):waveContext.moveTo(x,y);}waveContext.stroke();}}
 function tickWaves(now){waveFrame=0;if(document.hidden||waveReduced.matches)return;if(now-waveLast>=33){waveTime+=Math.min((now-waveLast)/1000,.05)*.2;waveLast=now;paintWaves();}waveFrame=requestAnimationFrame(tickWaves);}
 function syncWaveMotion(){cancelAnimationFrame(waveFrame);waveFrame=0;waveLast=performance.now();paintWaves();if(!document.hidden&&!waveReduced.matches)waveFrame=requestAnimationFrame(tickWaves);}
 addEventListener('resize',resizeWaves);document.addEventListener('visibilitychange',syncWaveMotion);waveReduced.addEventListener('change',syncWaveMotion);new MutationObserver(paintWaves).observe(document.documentElement,{attributes:true,attributeFilter:['data-theme']});resizeWaves();syncWaveMotion();
 function playPageEmblems(id){const page=document.querySelector('[data-screen="'+id+'"]');if(!page)return;page.querySelectorAll('.page-art').forEach(art=>{art.classList.remove('emblem-enter');void art.offsetWidth;art.classList.add('emblem-enter');});}
 playPageEmblems(document.querySelector('[data-screen]:not([hidden])')?.dataset.screen||'calls');
 const importControls=node('aside',undefined,'import-controls');const ruleLabel=importRegulationField.closest('label');const serverControl=document.getElementById('go-connections');const dataControl=button('Редактировать данные',()=>show('storage'),'page-action import-data-link');
 const dataIcon=document.querySelector('.rail [data-go="storage"] svg')?.cloneNode(true);if(dataIcon){dataControl.replaceChildren(dataIcon,node('span','Редактировать данные'));}
 importControls.append(serverControl,dataControl,ruleLabel,importSidePanel);realImport.prepend(importControls);
 function animateWidgetContent(root,selector){if(!root||matchMedia('(prefers-reduced-motion: reduce)').matches)return;root.querySelectorAll(selector).forEach(el=>el.animate([{opacity:.2,transform:'translateY(6px)'},{opacity:1,transform:'translateY(0)'}],{duration:220,easing:'ease-out'}));}
 for(const [id,selector] of [['native-centers','.center-title-row,.directory-center>.note,.directory-members'],['native-regulations','.regulation-unified>div:not(.regulation-tabs-bar)']]){const host=document.getElementById(id);if(host)new MutationObserver(()=>animateWidgetContent(host,selector)).observe(host,{childList:true});}

 function fitImportDropArea(){importCards.style.minHeight='0px';}
 addEventListener('resize',fitImportDropArea);new ResizeObserver(fitImportDropArea).observe(realImport);new MutationObserver(()=>requestAnimationFrame(fitImportDropArea)).observe(importScreen,{attributes:true,attributeFilter:['hidden']});requestAnimationFrame(fitImportDropArea);

 const processingDock=node('div',undefined,'processing-dock');document.body.append(processingDock);processingDock.append(startProcessing);startProcessing.setAttribute('form','native-job-form');
 function syncProcessingDock(){processingDock.hidden=importScreen.hidden;}
 new MutationObserver(syncProcessingDock).observe(importScreen,{attributes:true,attributeFilter:['hidden']});syncProcessingDock();
 function normalizeWidgetAddButtons(){for(const selector of ['.center-switch-header>.center-add-inline','.regulation-tabs-bar .center-switch-header>button','.reference-widget-header>button','#native-regulations>.regulation-unified>.center-switch-header>button'])document.querySelectorAll(selector).forEach(control=>{if(control.classList.contains('widget-add-button'))return;control.classList.add('widget-add-button');control.innerHTML='<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" aria-hidden="true"><path d="M12 5v14M5 12h14"/></svg><span>Добавить</span>';});}
 normalizeWidgetAddButtons();new MutationObserver(normalizeWidgetAddButtons).observe(document.querySelector('[data-screen=storage]'),{childList:true,subtree:true});
 const valuesWidget=document.querySelector('.reference-library');if(valuesWidget){const title=valuesWidget.querySelector('.reference-widget-header h2');const heading=node('div',undefined,'illustrated-heading reference-page-heading');const art=node('div',undefined,'page-art');art.setAttribute('aria-hidden','true');art.innerHTML='<svg viewBox="0 0 98 90" fill="none" xmlns="http://www.w3.org/2000/svg"><g stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="25" y="19" width="48" height="52" rx="4"/><path d="M25 36h48M43 19v52M43 53h30"/></g></svg>';heading.append(art,title);valuesWidget.before(heading);decoratePageEmblem(art);}
 document.querySelectorAll('.import-journal-panel>.note,.activity-journal>.note').forEach(el=>el.remove());
 function fitRegulationPanel(){const center=document.querySelector('#native-centers>.directory-center');const rules=document.querySelector('#native-regulations>.regulation-unified');if(center&&rules)rules.style.minHeight=center.offsetHeight+'px';}
 const centerHost=document.getElementById('native-centers');if(centerHost)new ResizeObserver(fitRegulationPanel).observe(centerHost);addEventListener('resize',fitRegulationPanel);const ruleHost=document.getElementById('native-regulations');if(ruleHost)new MutationObserver(fitRegulationPanel).observe(ruleHost,{childList:true});fitRegulationPanel();

 const advancedSummary=advanced.querySelector('summary');let advancedAnimation=null;
 advancedSummary.addEventListener('click',event=>{if(matchMedia('(prefers-reduced-motion: reduce)').matches)return;event.preventDefault();const start=advanced.getBoundingClientRect().height;const opening=!advanced.open||advanced.dataset.closing==='true';advancedAnimation?.cancel();advanced.dataset.closing=String(!opening);if(opening)advanced.open=true;const target=opening?advanced.scrollHeight+2:advancedSummary.getBoundingClientRect().height+26;advanced.style.overflow='hidden';advancedAnimation=advanced.animate([{height:start+'px'},{height:target+'px'}],{duration:240,easing:'cubic-bezier(.2,.8,.2,1)'});advancedAnimation.onfinish=()=>{advanced.open=opening;advanced.style.overflow='';delete advanced.dataset.closing;advancedAnimation=null;};});
})();
