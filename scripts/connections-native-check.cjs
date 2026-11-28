const {chromium}=require('C:/Users/zonti/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
(async()=>{
 const browser=await chromium.connectOverCDP('http://127.0.0.1:9223');
 const candidates=browser.contexts().flatMap(c=>c.pages()).filter(p=>p.url().includes('skyinsight.example'));let page;for(const p of candidates)if(await p.locator('#native-job-form').count())page=p;
 if(!page)throw Error('Native UI missing');
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.waitForTimeout(5500);
 await page.locator('#menu-toggle').click();await page.locator('[data-go=settings]').click();
 await page.locator('#new-connection').click();
 await page.locator('#connection-editor [name=provider]').selectOption('local');
 await page.locator('#connection-editor [name=kind]').selectOption('dialog');
 await page.locator('#connection-editor [name=name]').fill('Synthetic QA connection');
 await page.locator('#connection-editor [name=model]').fill('synthetic-model');
 await page.locator('#connection-editor [name=approved]').check();
 await page.locator('#connection-editor [type=submit]').click();
 await page.waitForTimeout(400);
 console.log('Dialog closed after save:',!await page.locator('#connection-dialog').isVisible());
 console.log('Saved row:',await page.locator('.saved-connection').filter({hasText:'Synthetic QA connection'}).count());
 console.log('Unverified option disabled:',await page.locator('#active-dialog option').filter({hasText:'Synthetic QA connection'}).evaluate(el=>el.disabled));
 const result=await page.evaluate(()=>new Promise((resolve,reject)=>{
  const id='qa-list',timer=setTimeout(()=>reject(Error('timeout')),5000);
  const fn=e=>{if(e.data.id===id){clearTimeout(timer);chrome.webview.removeEventListener('message',fn);resolve(e.data);}};
  chrome.webview.addEventListener('message',fn);chrome.webview.postMessage({id,action:'connections.list'});
 }));
 if(result.error)throw Error(result.error);
 const item=result.result.find(c=>c.name==='Synthetic QA connection');
 if(!item)throw Error('Persistence failed');
 if('secret' in item)throw Error('Secret in listing');
 await page.locator('.saved-connection').filter({hasText:'Synthetic QA connection'}).getByText('Удалить',{exact:true}).click();
 await page.locator('dialog[open]').getByRole('button',{name:'Удалить',exact:true}).click();
 await page.waitForTimeout(300);
 console.log('Synthetic cleanup:',await page.locator('.saved-connection').filter({hasText:'Synthetic QA connection'}).count()===0);
 await page.locator('#new-connection').click();
 await page.waitForTimeout(600);await page.screenshot({path:'dist/qa-connection-editor.png'});await page.locator('#cancel-connection').click();
 await page.evaluate(()=>show('import'));await page.waitForTimeout(400);
 console.log('Persistent import form:',await page.locator('#native-job-form').isVisible());
 await page.screenshot({path:'dist/qa-real-import.png'});
 console.log('Native errors:',JSON.stringify(errors));
 await browser.close();if(errors.length)process.exitCode=1;
})();


