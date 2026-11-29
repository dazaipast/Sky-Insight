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
