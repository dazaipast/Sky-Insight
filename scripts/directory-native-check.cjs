const {chromium}=require('C:/Users/zonti/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
(async()=>{
 const browser=await chromium.connectOverCDP('http://127.0.0.1:9223');let page;
 for(const p of browser.contexts().flatMap(c=>c.pages()))if(await p.locator('#native-centers').count().catch(()=>0))page=p;
 if(!page)throw Error('Native directory UI missing');
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.locator('#startup').waitFor({state:'hidden',timeout:15000});
 await page.evaluate(()=>show('storage'));await page.waitForTimeout(500);
 await page.locator('.center-column').getByRole('button',{name:'Добавить колл-центр',exact:true}).click();
 await page.waitForTimeout(400);
 if(!await page.locator('.directory-editor').isVisible())throw Error('Editor missing');
 await page.locator('.directory-editor input[name=name]').fill('Synthetic UI draft');
 await page.locator('.directory-editor input[name=address]').fill('Synthetic address');
 await page.locator('.directory-editor').getByRole('button',{name:'Отмена'}).click();
 await page.locator('.directory-editor').waitFor({state:'detached',timeout:3000});
 await page.evaluate(()=>show('import'));await page.waitForTimeout(400);
 if(!await page.locator('#native-job-form select[name=person]').isVisible())throw Error('Operator selection missing');
 console.log('Native center editor, cancel without saving and operator selection OK; errors:',JSON.stringify(errors));
 await browser.close();if(errors.length)process.exitCode=1;
})();

