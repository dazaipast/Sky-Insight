const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const code=fs.readFileSync(require('node:path').join(__dirname,'../design/modern/assets/connections.js'),'utf8');
const draft=code.match(/function reviewDraft\(\)\{[^\n]+/)[0];
const coverage={elements:{reason:{value:'recording proof'}},dataset:{}};
const review={elements:{outcome:{value:'Клиент ушёл'},reason:{value:'client quote'}},dataset:{conflictWanted:'1'}};
const scope={detail:{id:'fixture'},detailPanel:{querySelector(selector){return selector.includes(':not(.recording-coverage)')?review:coverage;}}};
vm.createContext(scope);vm.runInContext(draft,scope);
assert.equal(scope.reviewDraft().outcome,'Клиент ушёл');
assert.equal(scope.reviewDraft().wanted,true);
scope.detailPanel.querySelector=()=>null;assert.equal(scope.reviewDraft(),null);
console.log('UI: recording coverage form does not intercept outcome draft; absent review is safe OK');

assert.match(code,/if\(native\)\{refresh\(\)\.catch/, 'Saved connections must load at startup independently of retention UI');
assert.match(code,/if\(id==='settings'\)refresh\(\)\.catch/, 'Settings must reload saved connections');
console.log('UI: saved connections load on startup and settings navigation OK');

const html=fs.readFileSync(require('node:path').join(__dirname,'../design/modern/pinterest.html'),'utf8');
const toggle=html.match(/function toggleStatsPerson\(id\)\{[^\n]+/)[0];
const selection={statsPeople:new Set(),renderStats(){this.renders=(this.renders||0)+1;}};vm.createContext(selection);vm.runInContext(toggle,selection);
selection.toggleStatsPerson('a');selection.toggleStatsPerson('b');assert.equal(selection.statsPeople.size,2);selection.toggleStatsPerson('a');assert.deepEqual([...selection.statsPeople],['b']);selection.toggleStatsPerson('b');assert.equal(selection.statsPeople.size,0);selection.toggleStatsPerson('a');selection.toggleStatsPerson('all');assert.equal(selection.statsPeople.size,0);
assert.match(code,/async function loadImportLogs\(\).*request\('jobs.page'/);assert.match(code,/confirmedTwice:true/);
console.log('UI: additive analytics selection, deselection, all reset and independent import history OK');
