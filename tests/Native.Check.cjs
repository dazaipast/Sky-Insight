const {chromium}=require('playwright'),{spawn}=require('node:child_process'),fs=require('node:fs'),os=require('node:os'),path=require('node:path'),net=require('node:net');
(async()=>{
 const folder=fs.mkdtempSync(path.join(os.tmpdir(),'SkyInsight-Test-'));
 const server=net.createServer();await new Promise(r=>server.listen(0,'127.0.0.1',r));const port=server.address().port;await new Promise(r=>server.close(r));
 const root=path.resolve(__dirname,'..'),dotnet=process.env.SKY_DOTNET||path.resolve(root,'../.tools/dotnet/dotnet.exe');
 const app=spawn(dotnet,[path.join(root,'src/SkyInsight/bin/Release/net10.0-windows/win-x64/SkyInsight.dll'),'--test-profile',folder],{windowsHide:true,stdio:'ignore',env:{...process.env,WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS:'--remote-debugging-port='+port}});
 let browser;
 try{
  let endpoint;for(let i=0;i<100;i++){if(app.exitCode!==null)throw Error('Test app exited: '+app.exitCode);try{const result=await fetch('http://127.0.0.1:'+port+'/json/version');endpoint=(await result.json()).webSocketDebuggerUrl;break;}catch{}await new Promise(r=>setTimeout(r,200));}
  if(!endpoint)throw Error('Native WebView2 debugging endpoint unavailable');
  browser=await chromium.connectOverCDP(endpoint);let page;
  for(let i=0;i<100;i++){page=browser.contexts().flatMap(c=>c.pages()).find(p=>p.url().startsWith('https://skyinsight.example/index.html'));if(page)break;await new Promise(r=>setTimeout(r,100));}
  if(!page)throw Error('Native application document missing');
  const errors=[];page.on('pageerror',e=>errors.push(e.message));await page.locator('#startup').waitFor({state:'hidden',timeout:20000});
  async function request(action,payload={}){return page.evaluate(({action,payload})=>new Promise((resolve,reject)=>{const id='native-test-'+Math.random();const timer=setTimeout(()=>reject(Error('Bridge timeout: '+action)),5000);const listener=e=>{if(e.data.id!==id)return;clearTimeout(timer);window.chrome.webview.removeEventListener('message',listener);e.data.error?reject(Error(e.data.error)):resolve(e.data.result);};window.chrome.webview.addEventListener('message',listener);window.chrome.webview.postMessage({id,action,...payload});}),{action,payload});}
  const jobs=await request('jobs.page',{page:1,pageSize:50});if(jobs.total!==0)throw Error('Test profile reused existing calls');
  const policy=await request('retention.read');if(policy.callDays!==null)throw Error('Test profile reused retention policy');
  await request('retention.save',{days:30,backupDays:60,auditDays:90,reason:'Native synthetic acceptance'});const saved=await request('retention.read');if(saved.callDays!==30||saved.backupDays!==60||saved.auditDays!==90)throw Error('Native policy persistence failed');
  const plan=await request('retention.preview');if(plan.preview.calls.length!==0||!plan.token)throw Error('Native preview failed');
  await page.evaluate(()=>show('settings'));if(!await page.getByRole('heading',{name:'Срок хранения звонков'}).isVisible())throw Error('Native retention settings missing');
  await page.evaluate(()=>show('storage'));const factsForm=page.locator('.reference-form');
  await factsForm.getByLabel('Условие / ключ',{exact:true}).fill('Native tariff / price');
  await factsForm.getByLabel('Правильное значение',{exact:true}).fill('500');await factsForm.getByLabel('Единица измерения',{exact:true}).fill('руб/месяц');
  await factsForm.getByLabel('Источник значения',{exact:true}).fill('Native synthetic source document');
  await factsForm.getByLabel('Действует с',{exact:true}).fill('2026-01-01');await factsForm.getByLabel('Действует по',{exact:true}).fill('2026-12-31');
  await factsForm.getByRole('button',{name:'Добавить версию значения'}).click();
  await page.getByRole('heading',{name:'Native tariff / price · версия 1',exact:true}).waitFor();
  const facts=await request('references.list');if(facts.length!==1||facts[0].value!=='500'||facts[0].effectiveUntil!=='2026-12-31')throw Error('Native reference persistence failed');
  await page.locator('.reference-library').getByRole('button',{name:'Архивировать версию'}).click();
  await page.waitForFunction(()=>document.querySelector('.reference-library').textContent.includes('В архиве'));
  const archived=await request('references.list');if(!archived[0].archived||archived[0].version!==1)throw Error('Native reference archive changed version');
  console.log('Native reference form: real SQLite create/read/archive and effective dates OK');
  if(errors.length)throw Error(errors.join('; '));
  console.log('Native WebView2: isolated empty profile, real bridge, SQLite retention save/read/preview and settings render OK');
  await request('app.testExit').catch(()=>{});await new Promise((resolve,reject)=>{if(app.exitCode!==null)return resolve();app.once('exit',resolve);setTimeout(()=>reject(Error('Native test did not exit')),5000);});
 }finally{if(app.exitCode===null)app.kill();if(browser)await browser.close().catch(()=>{});}
 console.log('Synthetic profile retained for inspection: '+folder);
})().catch(error=>{console.error(error);process.exitCode=1;});


