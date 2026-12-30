import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { Tool } from '../src/contexts/tool-library/domain/tool.js';
import { ToolLibrary } from '../src/contexts/tool-library/application/tool-library.js';
import { JsonManifestReader } from '../src/contexts/integration/infrastructure/json-manifest-reader.js';
import { Run } from '../src/contexts/execution/domain/run.js';
import { RunTool } from '../src/contexts/execution/application/run-tool.js';
const fixture=JSON.parse(await readFile(new URL('../docs/examples/mini-tool.json',import.meta.url),'utf8'));
const memory=()=>({items:[],list(){return this.items;},saveAll(tools){this.items=tools;}});
test('tool ordering persists, respects boundaries and keeps imported tools at the end',()=>{
  const repo=memory();let n=0;
  const app=new ToolLibrary(repo,new JsonManifestReader(),()=>String(++n));
  const add=name=>app.importStandard({name,location:'tools/'+name+'.exe'});
  const a=add('a'),b=add('b'),c=add('c');
  app.move(b.id,'up');assert.deepEqual(app.list().map(t=>t.name),['b','a','c']);
  app.move(b.id,'up');assert.deepEqual(app.list().map(t=>t.name),['b','a','c']);
  app.move(c.id,'down');assert.deepEqual(app.list().map(t=>t.name),['b','a','c']);
  app.move(a.id,'down');assert.deepEqual(app.list().map(t=>t.name),['b','c','a']);
  const restored=new ToolLibrary(repo,new JsonManifestReader(),()=> '4');
  assert.deepEqual(restored.list().map(t=>t.name),['b','c','a']);
  restored.importStandard({name:'d',location:'D:/tools/d.exe'});
  assert.deepEqual(restored.list().map(t=>t.name),['b','c','a','d']);
  assert.throws(()=>app.move('unknown','up'),/不存在/);
  assert.throws(()=>app.move(a.id,'sideways'),/无效/);
});
test('ordinary executable outside tools/ imports without manifest; favorites persist',()=>{
  const repo=memory();const app=new ToolLibrary(repo,new JsonManifestReader(),()=> 'external');
  const t=app.importStandard({name:'Unmodified exe',location:'D:/anywhere/app.exe'});
  assert.equal(t.mode,'standard');assert.equal(t.source,'external');app.toggleFavorite(t.id);assert.equal(app.list({favorites:true}).length,1);
});
test('manifest imports generate parameters; duplicate IDs do not overwrite',()=>{
  const repo=memory();const app=new ToolLibrary(repo,new JsonManifestReader(),()=> 'unused');
  const t=app.importManifest(fixture,'tools/my-tool');assert.equal(t.source,'workspace');assert.equal(t.parameters.length,4);
  assert.throws(()=>app.importManifest(fixture,'D:/external'),/已存在/);assert.equal(repo.items.length,1);
});
test('ordinary tools can also be stored in the default tools folder',()=>{
  const app=new ToolLibrary(memory(),new JsonManifestReader(),()=> 'workspace-tool');
  const tool=app.importStandard({name:'My tool',location:'tools/my-tool/tool.exe'});
  assert.equal(tool.source,'workspace');assert.equal(tool.mode,'standard');
});
test('protocol rejects unsupported versions, duplicate keys, invalid defaults and entry',()=>{
  const reader=new JsonManifestReader();
  assert.throws(()=>reader.read({...fixture,protocolVersion:'2.0'}));
  assert.throws(()=>reader.read({...fixture,parameters:[fixture.parameters[0],fixture.parameters[0]]}));
  assert.throws(()=>reader.read({...fixture,entry:{type:'executable'}}));
  assert.throws(()=>reader.read({...fixture,parameters:[{key:'q',label:'质量',type:'number',default:'high'}]}));
  assert.throws(()=>reader.read({...fixture,parameters:[{key:'f',label:'格式',type:'select',options:['png'],default:'jpg'}]}));
});
test('domain rejects tools without locations and terminal runs cannot complete twice',()=>{
  assert.throws(()=>new Tool({id:'x',name:'x',mode:'standard',location:''}));
  const run=new Run({id:'r',toolId:'t',toolName:'tool',startedAt:0,parameters:{}}).complete('ok',10);
  assert.equal(run.status,'succeeded');assert.throws(()=>run.complete('again',20));
});
test('run use case validates required fields before executor and accepts false/zero',async()=>{
  let calls=0;const saved=[];const runner=new RunTool({execute:async()=>{calls++;return 'ok';}},{save:r=>saved.push(r),list:()=>saved},()=> 'r',()=>100);
  const request={toolId:'t',toolName:'test',parameters:[{key:'n',type:'number',required:true,label:'数值'},{key:'b',type:'boolean',required:true,label:'开关'}],values:{n:'',b:false}};
  await assert.rejects(()=>runner.execute(request),/请填写/);assert.equal(calls,0);
  const result=await runner.execute({...request,values:{n:0,b:false}});assert.equal(result.status,'succeeded');assert.equal(saved[0].status,'running');assert.equal(saved[1].status,'succeeded');
});
test('executor errors produce a persisted failed run',async()=>{
  const saved=[];const runner=new RunTool({execute:async()=>{throw new Error('simulated failure');}},{save:r=>saved.push(r),list:()=>saved},()=> 'r',()=>100);
  const result=await runner.execute({toolId:'t',toolName:'tool',parameters:[],values:{}});
  assert.equal(result.status,'failed');assert.equal(saved.at(-1).output,'simulated failure');
});
