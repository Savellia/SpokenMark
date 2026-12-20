'use strict';
// Entirely offline, using the TEST build and synthetic meetings only.
const assert=require('node:assert/strict');
const path=require('node:path');
const fs=require('node:fs');
const {randomBytes,createHash}=require('node:crypto');
const root=path.resolve(__dirname,'../mcp/testbin');
const {serverFor,prepare}=require(path.join(root,'MCP/Remote/gateway.cjs'));
const one='Teams_2026-12-18_09-10-11-222',two='Meet_2026-12-19_10-20-30-333';
const hidden='Teams_2026-12-19_09-09-10-011',live='Manuel_2026-12-20_07-05-55';
const first=path.join(root,'fixtures',one),marker=path.join(first,'.mcp-ignore');
function snapshot(){
 const map={};
 for(const dir of ['fixtures','SemanticIndex'])if(fs.existsSync(path.join(root,dir))){
  for(const name of fs.readdirSync(path.join(root,dir),{recursive:true})){
   const f=path.join(root,dir,name);
   if(fs.statSync(f).isFile())map[f]=[fs.statSync(f).mtimeMs,createHash('sha256').update(fs.readFileSync(f)).digest('hex')];
  }
 }
 return map;
}
const before=snapshot();
async function test(){
 let current,connected=0;
 const rpc=await prepare([one]);
 for(const ids of [[live],[hidden],[]])await assert.rejects(prepare(ids));
 const {server,bind}=serverFor(rpc,Date.now()+3600000,x=>{if(x.kind==='pin')current=x.pin;if(x.kind==='connected')connected++;});
 await new Promise(ok=>server.listen(0,'127.0.0.1',ok));
 const base='http://127.0.0.1:'+server.address().port;
 bind(base);
 const resource=base+'/mcp';
 async function req(p,status=200,body,more={}){
  const res=await fetch(base+p,{redirect:'manual',method:body===undefined?'GET':'POST',
   headers:{'content-type':typeof body==='string'?'application/x-www-form-urlencoded':'application/json',...more},
   body:body===undefined?undefined:typeof body==='string'?body:JSON.stringify(body)});
  assert.equal(res.status,status,p.split('?')[0]+' HTTP '+res.status+' expected '+status);
  return res;
 }
 const enc=v=>new URLSearchParams(v).toString();
 const get=async p=>(await req(p)).json();
 async function json(p,v,headers){return (await req(p,200,v,headers)).json();}
 try{
  const challenge=await req('/mcp',401,{});
  assert.match(challenge.headers.get('www-authenticate'),/resource_metadata=.*oauth-protected-resource\/mcp/);
  assert.equal((await get('/.well-known/oauth-protected-resource/mcp')).resource,resource);
  assert.equal((await get('/.well-known/oauth-protected-resource')).authorization_servers[0],base);
  const meta=await get('/.well-known/oauth-authorization-server');
  assert.equal(meta.issuer,base);assert.equal(meta.authorization_response_iss_parameter_supported,true);
  await req('/register',400,{redirect_uris:['https://example.org/callback']});
  await req('/mcp',403,{},{origin:'https://example.org'});
  await req('/mcp',405);
  console.log('Discovery, origins, callbacks and authentication OK');
  async function connect(callback,method){
   const reg=await (await req('/register',201,{redirect_uris:[callback],grant_types:['authorization_code','refresh_token'],token_endpoint_auth_method:method})).json();
   const client_id=reg.client_id;
   const secret=randomBytes(32).toString('base64url');
   const a={client_id,redirect_uri:callback,response_type:'code',resource,scope:'meetings.read',state:'echo+test=1',
    code_challenge_method:'S256',code_challenge:createHash('sha256').update(secret).digest('base64url')};
   await req('/authorize?'+enc({...a,scope:'all'}),400);
   await req('/authorize?'+enc({...a,resource:'https://example.org/mcp'}),400);
   await req('/authorize?'+enc({...a,code_challenge_method:'plain'}),400);
   const page=await req('/authorize?'+enc(a));
   assert.equal(page.headers.get('referrer-policy'),'strict-origin');
   const html=await page.text();
   const request=html.match(/name="request" value="([^"]+)"/)[1];
   assert(!html.includes(current));assert(!html.includes(one));
   const origin={origin:base},pin=current;
   await req('/consent',403,enc({request,pin:'incorrect',accept:'yes'}),origin);
   const accept=enc({request,pin,accept:'yes'});
   for(const headers of [{},{origin:'null'},{origin:'https://chatgpt.com'},{origin:'https://example.org'}]){
    const rejected=await req('/consent',403,accept,headers);
    assert.equal((await rejected.json()).error,'invalid_origin');
    assert.equal(pin,current);
   }
   const reply=await req('/consent',303,accept,origin);
   assert.equal(reply.headers.get('referrer-policy'),'no-referrer');
   await req('/consent',400,accept,origin);
   assert.notEqual(current,pin);
   const redir=new URL(reply.headers.get('location'));
   assert.equal(redir.searchParams.get('iss'),base);assert.equal(redir.searchParams.get('state'),a.state);
   assert.equal(redir.origin+redir.pathname,callback);
   const auth=method==='client_secret_basic'?{authorization:'Basic '+Buffer.from(client_id+':'+reg.client_secret).toString('base64')}:{};
   const shared=method==='client_secret_post'?{client_id,client_secret:reg.client_secret}:{client_id};
   const grant={...shared,grant_type:'authorization_code',code:redir.searchParams.get('code'),code_verifier:secret,resource,redirect_uri:callback};
   await req('/token',400,enc({...grant,code_verifier:randomBytes(32).toString('base64url')}),auth);
   await req('/token',400,enc({...grant,resource:'https://example.org/mcp'}),auth);
   const token=await json('/token',enc(grant),auth);
   await req('/token',400,enc(grant),auth);
   assert.equal(token.scope,'meetings.read');
   const rotation=enc({...shared,grant_type:'refresh_token',refresh_token:token.refresh_token,resource});
   const replacement=await json('/token',rotation,auth);
   await req('/token',400,rotation,auth);
   await req('/mcp',401,{},{authorization:'Bearer '+token.access_token});
   return {authorization:'Bearer '+replacement.access_token};
  }
  const headers=await connect('https://chatgpt.com/connector_platform_oauth_redirect','none');
  const claude=await connect('https://claude.ai/api/mcp/auth_callback','client_secret_post');
  await connect('https://chatgpt.com/connector/oauth/1234_abc','client_secret_basic');
  assert.equal(connected,6);
  console.log('Three OAuth flows, consent, issuer, S256, one-use codes, resource binding and refresh rotation OK');
  let i=0;
  async function call(method,params={},h=headers){return json('/mcp',{id:++i,jsonrpc:'2.0',method,params},h);}
  const invoke=(name,args)=>call('tools/call',{name,arguments:args});
  const init=await call('initialize',{protocolVersion:'2025-11-25'});
  assert.equal(init.result.protocolVersion,'2025-11-25');
  await req('/mcp',202,{jsonrpc:'2.0',method:'notifications/initialized'},headers);
  const schema=await call('tools/list',{},claude);
  assert.equal(schema.result.tools.length,5);
  for(const t of schema.result.tools){
   assert(t.annotations.readOnlyHint&&!t.inputSchema.properties.draft&&t.securitySchemes[0].type==='oauth2');
  }
  for(const tool of ['add_note','open_recording','get_live_transcript','list_notes','get_status'])assert((await invoke(tool,{})).error);
  assert((await invoke('get_context',{meeting_id:one,index:0,draft:true})).error);
  console.log('Only five authenticated read-only tools OK');
  const list=(await invoke('list_meetings',{})).result.structuredContent;
  assert.equal(list.total,1);assert.equal(list.items[0].meeting_id,one);assert(!('playable' in list.items[0]));
  for(const id of [two,hidden,live])assert((await invoke('get_transcript',{meeting_id:id})).result.isError);
  const context=(await invoke('get_context',{meeting_id:one,index:0})).result.structuredContent;
  assert.equal(context.focus_index,0);
  assert.equal((await invoke('get_transcript',{meeting_id:one})).result.structuredContent.total,4);
  const hits=(await invoke('search_transcripts',{query:'budget'})).result.structuredContent;
  assert.equal(hits.total,1);
  if(!process.argv.includes('--without-semantic')){
  const sense=(await invoke('search_semantic',{query:'Qui va envoyer la facture ?'})).result.structuredContent;
  assert.equal(sense.total,4);assert(sense.items.every(it=>it.meeting_id===one));
  assert.equal(sense.items[0].segment.index,3);
  }
  assert(!fs.existsSync(marker));fs.writeFileSync(marker,'',{flag:'wx'});
  try{
   const r=(await invoke('list_meetings',{})).result;
   assert(r.isError||!r.structuredContent.total);
   assert((await invoke('get_transcript',{meeting_id:one})).result.isError);
  }finally{fs.unlinkSync(marker);}
  assert.deepEqual(snapshot(),before);
  console.log('Selection, context, keyword filtering, exclusions and unchanged archives OK');
 }finally{server.closeAllConnections();server.close();}
}
test().then(()=>console.log('PASS')).catch(e=>{console.error(e.message.slice(0,170),e.stack.split('\n').filter(l=>l.includes('at ')).slice(0,2));process.exitCode=1;});
