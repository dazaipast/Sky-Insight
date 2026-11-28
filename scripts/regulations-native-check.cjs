const {chromium}=require('C:/Users/zonti/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
(async()=>{
 const browser=await chromium.connectOverCDP('http://127.0.0.1:9223');
 let page;
 for(const p of browser.contexts().flatMap(c=>c.pages()))if(await p.locator('.native-regulation-form').count().catch(()=>0))page=p;
 if(!page)throw Error('Native regulation UI missing');
 const errors=[];page.on('pageerror',e=>errors.push(e.message));await page.locator('#startup').waitFor({state:'hidden',timeout:15000});
 await page.evaluate(()=>show('storage'));await page.waitForTimeout(600);
 if(!await page.locator('.native-regulation-form').isVisible())throw Error('Import form hidden');
 await page.screenshot({path:'dist/qa-regulations-native.png'});
 await page.evaluate(()=>show('import'));await page.waitForTimeout(400);
 if(!await page.locator('#native-job-form select[name=regulation]').isVisible())throw Error('Regulation version selection missing');
 console.log('Native regulation library and version selection OK; errors:',JSON.stringify(errors));
 await browser.close();if(errors.length)process.exitCode=1;
})();

