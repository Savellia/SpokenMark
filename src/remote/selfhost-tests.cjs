'use strict';
const assert=require('node:assert/strict');
const path=require('node:path');
const http=require('node:http');
const {create,endpoint}=require(path.resolve(__dirname,'../mcp/testbin/MCP/Remote/selfhost.cjs'));
async function main(){
 for(const bad of ['http://example.test','https://example.test/other','https://user@example.test','https://example.test:8443'])
   assert.throws(()=>endpoint(bad));
 const server=await create('https://example.test',()=>{});
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
 function status(headers={},url='/mcp',method='POST'){
  return new Promise((resolve,reject)=>{
    const req=http.request({host:'127.0.0.1',port:server.address().port,path:url,method,
       headers:{host:'example.test','x-forwarded-proto':'https','content-type':'application/json',...headers}},
       res=>{res.resume();resolve(res.statusCode);});
    req.on('error',reject);req.end(method==='POST'?'{}':undefined);
  });
 }
 try{
  assert.equal(await status({},'/.well-known/oauth-authorization-server','GET'),200);
  assert.equal(await status(),401);
  assert.equal(await status({host:'bad.test'}),403);
  assert.equal(await status({'x-forwarded-proto':'http'}),403);
  assert.equal(await status({origin:'https://bad.test'}),403);
  console.log('Self-hosted discovery, proxy headers and authorization checks OK');
 }finally{server.close();}
}
main().catch(e=>{console.error(e);process.exitCode=1;});
