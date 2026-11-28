const {chromium}=require('C:/Users/zonti/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
(async()=>{
 const browser=await chromium.connectOverCDP('http://127.0.0.1:9223');
 const page=browser.contexts().flatMap(c=>c.pages()).find(p=>p.url().includes('skyinsight.example'));
 const result=await page.evaluate(async()=>{
  let seq=0;
  const request=(action,payload={})=>new Promise((resolve,reject)=>{
   const id='qa-vault-'+(++seq),timer=setTimeout(()=>reject(Error('timeout')),5000);
   const listener=e=>{if(e.data.id!==id)return;clearTimeout(timer);chrome.webview.removeEventListener('message',listener);e.data.error?reject(Error(e.data.error)):resolve(e.data.result);};
   chrome.webview.addEventListener('message',listener);chrome.webview.postMessage({id,action,...payload});
  });
  const before=await request('status');
  if(before.services.some(s=>s.service==='studio'))return {skipped:'Existing user credentials'};
  try{
   await request('save',{service:'studio',key:'synthetic-qa-key-never-sent',folder:'synthetic-folder'});
   const after=await request('status');
   if(!after.services.some(s=>s.service==='studio'))throw Error('save failed');
   if(JSON.stringify(after).includes('synthetic-qa-key'))throw Error('secret leaked');
   return {save:true,statusRedacted:true};
  }finally{await request('delete',{service:'studio'});}
 });
 console.log('Native credential save/status/delete:',JSON.stringify(result));
 await browser.close();
})();
