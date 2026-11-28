const {chromium}=require('C:/Users/zonti/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
(async()=>{
 const browser=await chromium.connectOverCDP('http://127.0.0.1:9223');
 const pages=browser.contexts().flatMap(c=>c.pages());
 const page=pages.find(p=>p.url().includes('skyinsight.example'));
 if(!page)throw Error('Native UI not loaded');
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.waitForTimeout(5500);
 await page.locator('#menu-toggle').click();
 if(await page.locator('#menu-toggle').getAttribute('aria-expanded')!=='true')throw Error('Native menu failed');
 await page.locator('[data-go=settings]').click();
 await page.waitForTimeout(500);
 const result=await page.evaluate(()=>new Promise((resolve,reject)=>{
 const timer=setTimeout(()=>reject(Error('Native bridge timeout')),6000);
 const listener=e=>{if(e.data.id==='qa-status'){clearTimeout(timer);chrome.webview.removeEventListener('message',listener);resolve({ok:!e.data.error,count:e.data.result?.services?.length});}};
 chrome.webview.addEventListener('message',listener);chrome.webview.postMessage({id:'qa-status',action:'status'});
 }));
 console.log('Native bridge status:',JSON.stringify(result));
 const form=page.locator('.credential-card').last();
 await form.locator('[data-action=check]').click();
 await page.waitForTimeout(600);
 console.log('Empty key check:',await form.locator('.credential-status').innerText());
 await form.scrollIntoViewIfNeeded();
 await page.screenshot({path:'dist/qa-native-credentials.png'});
 console.log('Native page errors:',JSON.stringify(errors));
 await browser.close();
 if(!result.ok||errors.length)process.exitCode=1;
})();

