
const {chromium}=require('playwright');
const path=require('path');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 const page=await browser.newPage({viewport:{width:1440,height:1100}});
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.addInitScript(()=>{
  const handlers=new Set();window.__requests=[];
  const analysis={textRoleMarkup:{parts:[{id:'line-1-part-1',text:'Добрый день, меня зовут Анна.',roleSuggestion:'operator',roleConfirmed:false,reason:'Автоматическое предположение'}]},wireVersion:'id-analysis-1',schemaVersion:'2.0',summary:'Учебный результат',outcome:'Клиент ушёл',reason:'Договор у конкурента',conflict:true,outcomeEvidence:[{quote:'Я уже оформил договор у конкурента.',startSeconds:80,speaker:'клиент'}],coverage:{assessed:1,unverifiable:0,notApplicable:0,requiresReview:0},warnings:[],checks:[{id:'check-1',statusCode:'REVIEW_REQUIRED',modelStatus:'POSSIBLE_MISMATCH',proposedExpectedValue:'Учебный эталон',observedValue:'Учебное наблюдение',requirementId:'source-1',requirement:'Представиться',requirementType:'обязательное',regulationQuote:'Оператор должен представиться.',completeness:'выполнено полностью',correctness:'не проверено',evidence:[{quote:'Добрый день, меня зовут Анна.',utteranceId:'line-1',startSeconds:12,speaker:'оператор'}]}]};
  const job={id:'fixture',title:'Учебный звонок.wav',person:'Тестовый оператор',operatorId:'synthetic',centerName:'Учебный центр',created:new Date().toISOString(),file:'fixture.wav',state:'ready',transcript:'[00:12] Оператор: Добрый день, меня зовут Анна.'+String.fromCharCode(10)+'[01:20] Клиент: Я уже оформил договор у конкурента.',analysis:JSON.stringify(analysis),error:'',review:'',duration:120,regulation:'Оператор должен представиться.',regulationName:'Вводные фразы',regulationVersion:1,basis:'Синтетический тест',audio:{name:'Test STT',model:'fixture'},dialog:{name:'Test LLM',model:'fixture'}};
  window.chrome=window.chrome||{};
  window.chrome.webview={addEventListener:(name,fn)=>handlers.add(fn),removeEventListener:(name,fn)=>handlers.delete(fn),postMessage:message=>{window.__requests.push(message);
   const result=message.action==='jobs.exportPage' ? {
     items: [{ ...job, date: job.created.slice(0,10), tags: [], outcome: 'Не определён' }],
     total: 1, page: 1, pages: 1, matched: 0, ids: ['fixture'],
     choices: { people: [job.person], tags: [], outcomes: ['Не определён'] }
   } : message.action==='jobs.xlsx' ? { count: 1, name: 'test.xlsx', message: 'Готово' } :
   message.action==='connections.audit'?[{id:'audit-fixture',connectionId:'connection-audit-fixture',action:'connections.save',actor:'Synthetic administrator',created:'2026-11-28T10:00:00Z'}]:message.action==='references.list'?[]:message.action==='retention.read'?{callDays:null,reason:''}:message.action==='retention.preview'?{preview:{calls:[{id:'fixture',title:'Expired synthetic call',created:'2026-01-01'}]},token:'synthetic-token'}:message.action==='status'?{services:[]}:message.action==='connections.list'?[{id:'llm-test',name:'Synthetic LLM',provider:'local',kind:'dialog',endpoint:'http://127.0.0.1/v1',model:'test',enabled:true,approved:true,verified:true,timeout:120,auth:'bearer'}]:message.action==='jobs.get'?job:message.action==='jobs.page'?{items:[job],ids:[job.id],allIds:[job.id],total:1,page:1,pageSize:50,operators:[job.person],topics:[],stats:[]}:message.action==='jobs.list'?[job]:message.action==='directory.list'?{centers:[],operators:[]}:message.action==='regulations.list'?[{id:'rules-new',name:'New synthetic rules',version:2,created:'2026-11-01',hash:'synthetic',text:'New rules',blocks:'[]',effectiveFrom:'2026-01-01',effectiveUntil:'2026-12-31',archived:false}]:message.action==='jobs.versions'?[]:{ok:true};
   queueMicrotask(()=>handlers.forEach(fn=>fn({data:{id:message.id,result}})));
  }};
 });
 const samples=16000*120,wave=Buffer.alloc(44+samples*2);
 wave.write('RIFF');wave.writeUInt32LE(wave.length-8,4);wave.write('WAVEfmt ',8);wave.writeUInt32LE(16,16);wave.writeUInt16LE(1,20);wave.writeUInt16LE(1,22);wave.writeUInt32LE(16000,24);wave.writeUInt32LE(32000,28);wave.writeUInt16LE(2,32);wave.writeUInt16LE(16,34);wave.write('data',36);wave.writeUInt32LE(samples*2,40);
 await page.route('https://audio.skyinsight.example/**',route=>{
  const match=route.request().headers()['range']?.match(/bytes=([0-9]+)-([0-9]*)/);
  if(match){const start=Number(match[1]),end=match[2]?Math.min(Number(match[2]),wave.length-1):wave.length-1;return route.fulfill({status:206,contentType:'audio/wav',headers:{'accept-ranges':'bytes','content-range':'bytes '+start+'-'+end+'/'+wave.length},body:wave.subarray(start,end+1)});}
  return route.fulfill({status:200,contentType:'audio/wav',headers:{'accept-ranges':'bytes'},body:wave});
 });
 await page.goto('file:///'+path.resolve('design/modern/pinterest.html').split(path.sep).join('/'));
 await page.locator('#startup').waitFor({state:'hidden',timeout:15000});
 await page.locator('.call-table').getByRole('button',{name:'Подробнее'}).click();
 await page.waitForTimeout(600);
 const detail=page.locator('.native-call-detail'),text=await detail.innerText();
 if(!text.includes('Полнота: выполнено полностью')||!text.includes('Корректность: не проверено')||!text.includes('Оценено: 1'))throw Error('Structured analysis missing');
 await detail.locator('.text-role-proposals summary').click();
 if(!await detail.getByText('Предположительно оператор · line-1-part-1',{exact:true}).isVisible())throw Error('Text-role proposal not shown');
 if(!await detail.getByText('Это смысловая разметка нейросетью, а не подтверждённые голоса. Исходная расшифровка сохранена.',{exact:true}).isVisible())throw Error('Role uncertainty missing');
 await page.waitForFunction(()=>document.querySelector('.native-call-detail audio').readyState>0);
 if(await detail.locator('.id-analysis-status').innerText()!=='Требует проверки')throw Error('ID status label missing');
 if(!await detail.getByText('Эталон, предложенный моделью (проверьте источник): Учебный эталон',{exact:true}).isVisible())throw Error('Unverified expected value presented without qualification');
 await detail.getByRole('button',{name:/0:12 · line-1 · Добрый/}).click();
 await page.waitForFunction(()=>!document.querySelector('.native-call-detail audio').paused&&Math.abs(document.querySelector('.native-call-detail audio').currentTime-12)<2,{},{timeout:5000});
 await detail.getByRole('button',{name:'Исправить оценку',exact:true}).click();
 const checkDialog=page.locator('dialog.connection-dialog');
 await checkDialog.getByLabel('Полнота',{exact:true}).selectOption('выполнено частично');
 await checkDialog.getByLabel('Основание решения и подтверждающие реплики',{exact:true}).fill('Проверен фрагмент 00:12.');

 await checkDialog.getByRole('button',{name:'Сохранить оценку',exact:true}).click();
 await checkDialog.waitFor({state:'detached',timeout:3000});
 const correction=await page.evaluate(()=>window.__requests.findLast(r=>r.action==='jobs.correctCheck'));
 if(correction.checkId!=='check-1'||correction.completeness!=='выполнено частично'||!correction.reason)throw Error('Manual check request missing');
 const coverage=detail.locator('.recording-coverage');
 await coverage.getByLabel('Запись содержит весь разговор от начала до конца').check();
 await coverage.getByLabel('Расшифровка сверена с записью, пропусков и неразборчивых фрагментов нет').check();
 await coverage.getByLabel('Основание проверки',{exact:true}).fill('Synthetic full review');
 await coverage.getByRole('button',{name:'Сохранить проверку полноты'}).click();
 await page.waitForFunction(()=>window.__requests.some(r=>r.action==='jobs.coverage'));
 const proof=await page.evaluate(()=>window.__requests.findLast(r=>r.action==='jobs.coverage'));
 if(!proof.complete||!proof.transcriptComplete||proof.reason!=='Synthetic full review')throw Error('Coverage form lost proof');
 await detail.getByRole('button',{name:'Разметить участников',exact:true}).click();
 const speakerDialog=page.locator('.speaker-editor');
 await speakerDialog.getByLabel('Роль реплики 1',{exact:true}).selectOption('клиент');
 await speakerDialog.locator('textarea[name=reason]').fill('Синтетическая проверка ручной разметки.');
 await speakerDialog.getByRole('button',{name:'Сохранить новую версию',exact:true}).click();
 await speakerDialog.waitFor({state:'detached',timeout:3000});
 const markup=await page.evaluate(()=>window.__requests.findLast(r=>r.action==='jobs.markTranscript'));
 if(markup.roles['0']!=='клиент'||!markup.reason)throw Error('Role marking request missing');
 await detail.getByLabel('Регламент повторного анализа').selectOption('rules-new');
 await detail.getByRole('button',{name:'Повторный анализ',exact:true}).click();
 await page.waitForFunction(()=>window.__requests.some(r=>r.action==='jobs.reanalyze'&&r.regulationId==='rules-new'&&r.dialogId==='llm-test'));
 await detail.getByRole('button',{name:'Все звонки',exact:true}).click();

 await page.evaluate(()=>show('reports'));await page.waitForTimeout(400);
 await page.getByRole('button',{name:'Экспорт в Excel',exact:true}).click();
 const exportDialog=page.locator('.report-export-dialog');
 if(!await exportDialog.isVisible())throw Error('Export scope dialog missing');
 await exportDialog.locator('tbody input[type=checkbox]').check();
 if(!(await exportDialog.locator('.export-count').innerText()).includes('1'))throw Error('Export count missing');
 await exportDialog.getByRole('button',{name:'Экспортировать',exact:true}).click();
 await exportDialog.getByRole('heading',{name:'Отчёт сохранён'}).waitFor();
 await exportDialog.getByRole('button',{name:'Закрыть'}).click();
 await exportDialog.waitFor({state:'detached',timeout:3000});
 const exported=await page.evaluate(()=>window.__requests.findLast(r=>r.action==='jobs.xlsx'));
 if(exported.jobIds.length!==1||exported.jobIds[0]!=='fixture')throw Error('Wrong export selection sent');
 await page.evaluate(()=>show('settings'));
 const retention=page.locator('section.connection-manager').filter({has:page.getByRole('heading',{name:'Срок хранения звонков'})});
 await retention.getByLabel('Дней хранения',{exact:true}).fill('30');await retention.getByLabel('Дней хранения резервных копий').fill('60');await retention.getByLabel('Дней хранения журналов').fill('90');await retention.getByLabel('Основание политики').fill('Synthetic retention policy');
 await retention.getByRole('button',{name:'Сохранить срок хранения'}).click();
 await page.waitForFunction(()=>window.__requests.some(r=>r.action==='retention.save'&&r.backupDays===60&&r.auditDays===90));
 await retention.getByRole('button',{name:'Посмотреть записи для очистки'}).click();
 await retention.getByText('Expired synthetic call',{exact:false}).waitFor();
 if(await page.evaluate(()=>window.__requests.some(r=>r.action==='retention.delete')))throw Error('Preview deleted data without confirmation');
 await retention.getByRole('button',{name:'Подтвердить очистку'}).click();
 await page.waitForFunction(()=>window.__requests.some(r=>r.action==='retention.delete'&&r.token==='synthetic-token'));
 console.log('Retention settings, preview and explicit confirmation token OK (synthetic bridge only)');
 await page.evaluate(()=>show('storage'));
 await page.locator('#activity-log').getByText(/Сохранение подключения.*connection-audit-fixture/).waitFor();
 console.log('Connection audit: read-only event displayed with action, actor and connection ID OK');
 const importRules=page.locator('.native-regulation-form');
 await importRules.getByLabel('Действует с',{exact:true}).fill('2026-01-01');await importRules.getByLabel('Действует по',{exact:true}).fill('2026-12-31');
 await importRules.getByRole('button',{name:'Импортировать документ'}).click();
 await page.waitForFunction(()=>window.__requests.some(r=>r.action==='regulations.import'&&r.effectiveFrom==='2026-01-01'&&r.effectiveUntil==='2026-12-31'));
 await page.getByText('Период: 2026-01-01 — 2026-12-31',{exact:true}).waitFor();
 console.log('Regulation periods: import form, library display and selected reanalysis version OK');
 console.log('Structured analysis, evidence seek and selected Excel export scope OK; errors:',JSON.stringify(errors));
 await browser.close();if(errors.length)process.exitCode=1;
})();





