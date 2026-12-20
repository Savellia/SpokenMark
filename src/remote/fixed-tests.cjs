'use strict';
// A full round trip through the local Workers runtime. Never accesses a public service.
const {Miniflare}=require('miniflare');
const {randomBytes,createHash}=require('node:crypto');
const path=require('node:path');
const assert=require('node:assert/strict');
const key=randomBytes(32).toString('base64url');
const hash=createHash('sha256').update(key).digest('hex');
const origin='https://spokenmark-'+hash.slice(0,16)+'.example.workers.dev';
const remote=path.resolve(__dirname,'../mcp/testbin/MCP/Remote');
const {serverFor,prepare,checkDiscovery}=require(path.join(remote,'gateway.cjs'));
const relay=require(path.join(remote,'relay.cjs'));
const {auth}=require(path.join(remote,'oauth.cjs'));
const fs=require('node:fs');
const {project}=require(path.join(remote,'setup.cjs'));
const local=path.resolve(__dirname,'../fixed/dry');
fs.mkdirSync(local,{recursive:true});
project(local,hash);
const {workerOptions}=require('wrangler').unstable_getMiniflareWorkerOptions(path.join(local,'wrangler.json'));
const opts=require('miniflare').convertV4MiniflareOptions({workers:[{
  name:workerOptions.name,compatibilityDate:workerOptions.compatibilityDate,
  bindings:workerOptions.bindings,durableObjects:workerOptions.durableObjects,
  modules:[{type:'ESModule',path:path.join(local,'worker.mjs')}]}]});
const mf=new Miniflare(opts);
const one='Teams_2026-12-18_09-10-11-222',two='Meet_2026-12-19_10-20-30-333';
const enc=data=>new URLSearchParams(data).toString();
async function request(endpoint,expected,body,headers={}){
 const r=await mf.dispatchFetch(origin+endpoint,{redirect:'manual',method:body===undefined?'GET':'POST',
  headers:{'content-type':typeof body==='string'?'application/x-www-form-urlencoded':'application/json',...headers},
  body:typeof body==='string'?body:JSON.stringify(body)});
 assert.equal(r.status,expected,endpoint.split('?')[0]+' HTTP '+r.status+' expected '+expected);
 return r;
}
// Feed the native Workers WebSocket into the desktop adapter without DNS or TLS.
let closed=false;
global.WebSocket=class LocalSocket{
 constructor(url,protocols){
  assert.equal(url,origin.replace('https:','wss:')+'/_echo/connect');
  assert.deepEqual(protocols,['echo-v1','key.'+key]);
  open(key).then(r=>{
    this.protocol=r.headers.get('sec-websocket-protocol');
    this.readyState=1;socket=this.inner=r.webSocket;
    socket.accept();
    socket.addEventListener('message',e=>this.onmessage(e));
    socket.addEventListener('close',()=>this.onclose());
    this.onopen();
    this.send('ping');
  }).catch(()=>this.onerror());
 }
 send(msg){this.inner.send(msg);}
 close(){this.inner.close(1000,'end');}
};
let socket,server,saved='',pin='',labels='';
const open=k=>request('/_echo/connect',k===key?101:403,undefined,{'Upgrade':'websocket','Sec-WebSocket-Protocol':'echo-v1, key.'+k});
async function start(id){
 const gw=serverFor(await prepare([id]),Date.now()+3600000,e=>{
  if(e.kind==='pin')pin=e.pin;
  if(e.kind==='save'){saved=e.state;labels=e.labels;}
 },{saved});
 server=gw.server;
 await new Promise(ok=>server.listen(0,'127.0.0.1',ok));gw.bind(origin);
 closed=false;
 await relay.attach({origin,key},server.address().port,()=>{closed=true;});
 await checkDiscovery(origin,(url,init)=>mf.dispatchFetch(url,init));
 const meta=await request('/.well-known/oauth-protected-resource/mcp',200);
 assert.equal((await meta.json()).resource,origin+'/mcp');
 assert.equal((await request('/mcp',401,{})).headers.get('www-authenticate').includes(origin),true);
}
async function stop(){
 socket.close(1000,'end');server.close();
 await new Promise(ok=>setTimeout(ok,220));await request('/mcp',503,{});assert(closed);
}
async function get(t,status=200){
 const r=await request('/mcp',status,{id:5,jsonrpc:'2.0',method:'tools/call',params:{name:'list_meetings',arguments:{}}},{authorization:'Bearer '+t});
 return JSON.stringify(await r.json());
}
async function test(){
 assert.throws(()=>relay.target({origin:origin+'.bad.test',key}));
 await request('/mcp',503,{});
 await open('A'.repeat(43));
 await request('/other',404);
 await assert.rejects(checkDiscovery(origin,(url,init)=>mf.dispatchFetch(url,init)));
 await start(one);
 await request('/mcp',413,'x'.repeat(33000));
 await request('/mcp',403,{},{origin:'https://example.org'});
 for(const broken of ['/.well-known/oauth-authorization-server','/.well-known/oauth-protected-resource/mcp','/.well-known/oauth-protected-resource','/mcp']){
  await assert.rejects(checkDiscovery(origin,(url,init)=>url===origin+broken?new Response('{}',{headers:{'content-type':'application/json'}}):mf.dispatchFetch(url,init)));
 }
 console.log('PASS OAuth discovery, offline 503, issuer, DCR, PKCE, challenge and incomplete metadata');
 const redirect_uri='https://claude.ai/api/mcp/auth_callback';
 const client=await (await request('/register',201,{redirect_uris:[redirect_uri],token_endpoint_auth_method:'client_secret_post'})).json();
 const cred={client_id:client.client_id,client_secret:client.client_secret};
 const code_verifier=randomBytes(48).toString('base64url');
 const code_challenge=createHash('sha256').update(code_verifier).digest('base64url');
 const consent=await request('/authorize?'+enc({client_id:client.client_id,redirect_uri,response_type:'code',code_challenge,code_challenge_method:'S256',state:'test'}),200);
 const nonce=(await consent.text()).match(/name="request" value="([^"]+)"/)[1];
 assert.equal(saved,'');
 const approved=await request('/consent',303,enc({request:nonce,accept:'yes',pin}),{origin});
 const code=new URL(approved.headers.get('location')).searchParams.get('code');
 const tokens=await (await request('/token',200,enc({...cred,redirect_uri,grant_type:'authorization_code',code_verifier,code}))).json();
 assert.equal(labels,'Claude');
 assert(![tokens.access_token,tokens.refresh_token,cred.client_secret,pin,one].some(x=>saved.includes(x)));
 assert.throws(()=>auth('https://other.invalid',Date.now()+60000,()=>{},{saved}));
 const redirect2='https://chatgpt.com/connector_platform_oauth_redirect';
 const chat=await (await request('/register',201,{redirect_uris:[redirect2],token_endpoint_auth_method:'none'})).json();
 const chatPage=await request('/authorize?'+enc({client_id:chat.client_id,redirect_uri:redirect2,response_type:'code',code_challenge,code_challenge_method:'S256',state:'chat'}),200);
 assert.equal(chatPage.headers.get('referrer-policy'),'strict-origin');
 const chatNonce=(await chatPage.text()).match(/name="request" value="([^"]+)"/)[1];
 for(const headers of [{},{origin:'null'},{origin:'https://chatgpt.com'}]){
  const denied=await request('/consent',403,enc({request:chatNonce,accept:'yes',pin}),headers);
  assert.equal((await denied.json()).error,'invalid_origin');
 }
 const ok=await request('/consent',303,enc({request:chatNonce,accept:'yes',pin}),{origin});
 assert.equal(ok.headers.get('referrer-policy'),'no-referrer');
 const chatCode=new URL(ok.headers.get('location')).searchParams.get('code');
 const chatTokens=await (await request('/token',200,enc({client_id:chat.client_id,redirect_uri:redirect2,grant_type:'authorization_code',code_verifier,code:chatCode}))).json();
 assert.equal(labels,'ChatGPT et Claude');
 const before=await get(tokens.access_token);assert(before.includes(one)&&!before.includes(two));
 await stop();
 await start(two);
 assert((await get(chatTokens.access_token)).includes(two));
 const after=await get(tokens.access_token);assert(after.includes(two)&&!after.includes(one));
 const refresh=enc({...cred,grant_type:'refresh_token',refresh_token:tokens.refresh_token});
 const renewed=await (await request('/token',200,refresh)).json();
 await get(tokens.access_token,401);await request('/token',400,refresh);
 assert((await get(renewed.access_token)).includes(two));
 await stop();
 await start(two);
 await get(tokens.access_token,401);await request('/token',400,refresh);
 await stop();
 const expired=JSON.parse(saved);
 expired.known.forEach(a=>a.until=Date.now()-1);
 const ended=auth(origin,Date.now()+60000,()=>{},{saved:JSON.stringify(expired)});
 assert(!ended.valid('Bearer '+renewed.access_token));
 saved='';
 await start(one);await get(renewed.access_token,401);await get(chatTokens.access_token,401);
 await request('/token',401,enc({...cred,grant_type:'refresh_token',refresh_token:renewed.refresh_token}));
 await stop();
 console.log('PASS workers.dev, WebSocket, OAuth/PKCE, restriction, offline 503, same URL, changed selection, rotation and unpair');
}
test().catch(e=>{console.error(e);process.exitCode=1;}).finally(async()=>{server?.close();await mf.dispose();});
