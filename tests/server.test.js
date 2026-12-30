import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from '../scripts/serve.mjs';
test('HTTP serves the entry page, modules, styles and protocol files',async t=>{
  const server=createServer();
  await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
  t.after(()=>new Promise(resolve=>{server.close(resolve);server.closeAllConnections();}));
  const base=`http://127.0.0.1:${server.address().port}`;
  for(const [url,type] of [['/','text/html'],['/src/bootstrap.js','text/javascript'],['/src/presentation/styles.css','text/css'],['/docs/examples/mini-tool.json','application/json'],['/docs/tool-protocol.md','text/plain']]) {
    const response=await fetch(base+url);assert.equal(response.status,200,url);assert.ok(response.headers.get('content-type').includes(type));assert.ok((await response.text()).length>0);
  }
  assert.equal((await fetch(base+'/not-found')).status,404);
  assert.equal((await fetch(base+'/%2e%2e%5cpackage.json')).status,403);
});
