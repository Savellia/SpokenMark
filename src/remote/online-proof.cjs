'use strict';
// A synthetic client only, never shipped in the runtime. No call to a provider.
const {randomBytes,createHash}=require('node:crypto');
const assert=require('node:assert/strict');
const enc=v=>new URLSearchParams(v).toString();
async function proof(input){
 const {url,pin}=JSON.parse(input);
 assert.match(url,/^https:\/\/[a-z0-9-]+\.trycloudflare\.com\/mcp$/);
 const base=new URL(url).origin;
 let step=0;
 async function req(path,body,headers={},status=200){
  step++;const res=await fetch(base+path,{method:body===undefined?'GET':'POST',redirect:'manual',signal:AbortSignal.timeout(20000),headers:{'content-type':typeof body==='string'?'application/x-www-form-urlencoded':'application/json',...headers},body:typeof body==='string'?body:JSON.stringify(body)});
  if(res.status!==status){process.stdout.write('step '+step+' HTTP '+res.status);throw Error('HTTP');}return res;
 }
 const callback='https://chatgpt.com/connector_platform_oauth_redirect';
 const reg=await (await req('/register',{redirect_uris:[callback],token_endpoint_auth_method:'none'},{},201)).json();
 const client_id=reg.client_id;
 const code_verifier=randomBytes(32).toString('base64url');
 const code_challenge=createHash('sha256').update(code_verifier).digest('base64url');
 const args={response_type:'code',redirect_uri:callback,client_id,scope:'meetings.read',code_challenge,code_challenge_method:'S256',resource:url,state:'dummy'};
 const page=await (await req('/authorize?'+enc(args))).text();
 const request=page.match(/name="request" value="([^"]+)"/)[1];
 const consent=await req('/consent',enc({request,pin,accept:'yes'}),{origin:base},303);
 const redir=new URL(consent.headers.get('location'));
 assert.equal(redir.searchParams.get('iss'),base);
 const code=redir.searchParams.get('code');
 const token=await (await req('/token',enc({grant_type:'authorization_code',code,code_verifier,client_id,redirect_uri:callback,resource:url}))).json();
 const headers={authorization:'Bearer '+token.access_token,'mcp-protocol-version':'2025-11-25',accept:'application/json, text/event-stream'};
 const tools=await (await req('/mcp',{jsonrpc:'2.0',id:1,method:'tools/list'},headers)).json();
 assert.equal(tools.result.tools.length,5);
 const list=await (await req('/mcp',{jsonrpc:'2.0',id:2,method:'tools/call',params:{name:'list_meetings',arguments:{}}},headers)).json();
 assert.equal(list.result.structuredContent.total,1);
 assert.equal(list.result.structuredContent.items[0].meeting_id,'Meet_2026-12-19_10-20-30-333');
 console.log('HTTPS DCR consent PKCE token list authenticated one fixture OK');
}
const rl=require('node:readline').createInterface({input:process.stdin});
rl.once('line',line=>proof(line).then(()=>process.exit(0)).catch(()=>process.exit(1)));
