const {chromium}=require('C:/Users/zonti/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const path=require('path');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 const page=await browser.newPage({viewport:{width:1440,height:1000}});
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.goto('file:///'+path.resolve('design/modern/pinterest.html').replaceAll('\\','/'));
 await page.waitForTimeout(5400);
 await page.locator('#menu-toggle').click();
 console.log('Menu expanded:',await page.locator('#menu-toggle').getAttribute('aria-expanded'));
 await page.locator('#menu-toggle').click();
 for(const id of ['calls','import','settings','summary','storage','logs','history','rules','reports']){
  await page.evaluate(id=>show(id),id);
  await page.waitForTimeout(600);
  await page.screenshot({path:'dist/qa-'+id+'.png',fullPage:true});
  console.log(id,await page.locator('[data-screen="'+id+'"]').isVisible());
 }
 await page.evaluate(()=>show('settings'));
 await page.locator('#new-connection').click();
 if(!await page.locator('#connection-dialog').isVisible())throw Error('Connection dialog not open');
 for(const provider of ['yandex','openai','anthropic','gemini','gigachat','salute','mistral','deepseek','qwen','deepgram','assembly','google','azure','local','compatible']){
  await page.locator('#connection-editor [name=provider]').selectOption(provider);
  console.log('provider',provider,await page.locator('#provider-help').innerText());
 }
 await page.locator('#cancel-connection').click();
 console.log('connection editor: OK');
 console.log('theme',await page.locator('html').getAttribute('data-theme'));
 console.log('errors',JSON.stringify(errors));
 await browser.close();
 if(errors.length)process.exitCode=1;
})();
