
(() => {
 const native = !!window.chrome?.webview;
 const pending = new Map();
 let sequence = 0;
 if(native) window.chrome.webview.addEventListener('message',event=>{
   const data=event.data, item=pending.get(data.id);if(!item)return;
   clearTimeout(item.timer);pending.delete(data.id);
   data.error?item.reject(new Error(data.error)):item.resolve(data.result);
 });
 function request(action,payload={}){
   if(!native)return Promise.reject(new Error('Откройте Windows-приложение: защищённое хранение ключей доступно в EXE.'));
   return new Promise((resolve,reject)=>{const id='credentials-'+(++sequence);const timer=setTimeout(()=>{pending.delete(id);reject(new Error('Операция не завершилась. Повторите запрос.'));},120000);pending.set(id,{resolve,reject,timer});window.chrome.webview.postMessage({id,action,...payload});});
 }
 const section=document.createElement('section');section.className='credential-section';
 section.innerHTML='<h2>Ключи Yandex Cloud</h2><p class="credential-help">Подключите распознавание и анализ отдельно. Ключи защищены вашей учётной записью Windows и не отображаются после сохранения.</p><div class="credential-grid"></div><p class="credential-help">Импорт: TXT с секретной частью ключа или JSON с полями api_key и folder_id. Авторизованный ключ с private_key не подходит.</p>';
 document.querySelector('.model-catalog').after(section);
 const cards=new Map();
 for(const [service,title,description] of [['speechkit','Yandex SpeechKit','Распознавание аудиозаписей'],['studio','Yandex AI Studio','Анализ диалогов и каталог моделей']]){
  const card=document.createElement('form');card.className='credential-card';
  card.innerHTML='<h3>'+title+'</h3><p class="credential-help">'+description+'</p><span class="credential-state">Ключ не добавлен</span><label>ID каталога<input name="folder" autocomplete="off" placeholder="Идентификатор каталога Yandex Cloud" required></label><label>Секретная часть API-ключа<input name="key" type="password" autocomplete="new-password" spellcheck="false" placeholder="Введите ключ для сохранения"></label><div class="credential-actions"><button class="solid" type="submit">Сохранить ключ</button><button type="button" data-action="import">Импортировать</button><button type="button" data-action="check">Проверить</button><button type="button" data-action="delete">Удалить</button></div><p class="credential-status" role="status" aria-live="polite"></p>';
  section.querySelector('.credential-grid').append(card);cards.set(service,card);
  const status=card.querySelector('.credential-status');
  async function perform(action){
    const buttons=[...card.querySelectorAll('button')];buttons.forEach(b=>b.disabled=true);
    status.dataset.error='false';status.dataset.ok='false';status.textContent=action==='import'?'Выберите файл ключа…':action==='check'?'Проверяем подключение…':'Выполняем…';
    try{
      const input=card.elements.key;const key=action==='save'?input.value:'';
      input.value='';
      const result=await request(action,{service,folder:card.elements.folder.value.trim(),...(action==='save'?{key}:{})});
      status.textContent=result.cancelled?'Импорт отменён.':result.message;
      if(action==='check'){
        const state=document.querySelector(service==='studio'?'#dialog-rows .access-state':'#audio-rows .access-state');
        if(state){state.textContent=result.verified?'Доступ подтверждён':'Нужен запрос аудио';state.dataset.access=result.verified?'yes':'unchecked';}
        document.getElementById('ping-note').textContent=result.message;
      }
      status.dataset.ok=String(!result.cancelled);
      await refresh();
      if(result.models?.length){const select=document.getElementById('dialog-model');select.replaceChildren(...result.models.map(id=>new Option(id.split('/').slice(3).join('/')||id,id)));if(typeof refreshPickers==='function')refreshPickers();}
    }catch(error){status.textContent=error.message;status.dataset.error='true';}
    finally{buttons.forEach(b=>b.disabled=false);if(native)refresh().catch(()=>{});}
  }
  card.onsubmit=event=>{event.preventDefault();if(!card.elements.key.value.trim()){status.textContent='Введите API-ключ или импортируйте файл.';return;}perform('save');};
  card.querySelectorAll('[data-action]').forEach(b=>b.onclick=()=>perform(b.dataset.action));
 }
 async function refresh(){
   const result=await request('status');
   cards.forEach((card,service)=>{const saved=result.services.find(s=>s.service===service);const state=card.querySelector('.credential-state');state.dataset.configured=String(!!saved);state.textContent=saved?'Ключ сохранён':'Ключ не добавлен';if(saved)card.elements.folder.value=saved.folder;card.querySelector('[data-action=delete]').disabled=!saved;});
 }
 if(native)refresh().catch(()=>{});else section.querySelector('.credential-help').textContent='В браузере доступен просмотр интерфейса. Добавление и защищённое хранение ключей работают в Windows-приложении.';
 document.getElementById('ping').onclick=async()=>{
  show('settings');section.scrollIntoView({behavior:matchMedia('(prefers-reduced-motion: reduce)').matches?'instant':'smooth',block:'start'});
  const card=cards.get('studio');card.querySelector('[data-action=check]').click();
 };
 const logs=document.querySelector('[data-screen=logs]');if(!logs.querySelector('.note')){const note=document.createElement('p');note.className='note';note.textContent='События текущего сеанса: загрузки, обработка и ошибки.';logs.querySelector('h1').closest('.illustrated-heading').after(note);}
 const history=document.querySelector('[data-screen=history] .hint');if(history)history.textContent='В текущей версии здесь отображаются события демонстрационного импорта. Физические резервные копии пока не создаются.';
 const reports=document.querySelector('[data-screen=reports] .hint');if(reports)reports.textContent='Экспорт PDF и XLSX пока не подключён. Ниже указан планируемый состав отчётов.';
 const rules=document.querySelector('[data-screen=rules]');if(rules){const action=document.createElement('button');action.className='page-action';action.textContent='Открыть библиотеку регламентов';action.onclick=()=>{show('storage');document.querySelector('.regulation-library').scrollIntoView({block:'start'});};rules.append(action);}
 const journal=document.querySelector('.call-journal');if(journal){const empty=document.createElement('p');empty.className='empty-description';empty.hidden=true;empty.textContent='По выбранным фильтрам звонков нет. Измените дату, оператора, тему, поиск или снимите фильтр статуса и нарушения.';journal.append(empty);const update=()=>{empty.hidden=[...journal.querySelectorAll('tbody tr')].some(r=>!r.hidden);};document.getElementById('q').addEventListener('input',update);document.querySelectorAll('[data-bucket-btn]').forEach(b=>b.addEventListener('click',update));update();}
 document.querySelectorAll('.call-table td:last-child button').forEach(button=>button.textContent='Подробнее');
})();
