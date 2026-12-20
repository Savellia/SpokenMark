'use strict';
// Use only the synthetic fixtures next to the TEST build.
const fs=require('node:fs'),path=require('node:path');
const assert=require('node:assert/strict');
const {createHash,randomBytes}=require('node:crypto');
const root=path.resolve(__dirname,'../mcp/testbin');
const {session,prepare,withReceipts}=require(path.join(root,'MCP/Remote/gateway.cjs'));
const {auth}=require(path.join(root,'MCP/Remote/oauth.cjs'));
const one='Teams_2026-12-18_09-10-11-222';
const two='Meet_2026-12-19_10-20-30-333';
const hidden='Teams_2026-12-19_09-09-10-011';
const future='Meet_2026-12-22_08-15-00-000';
const key=randomBytes(32).toString('base64url');
const origin='https://spokenmark-'+createHash('sha256').update(key).digest('hex').slice(0,16)+'.example.workers.dev';
const fixed={origin,key};
const config=session({automatic:true,fixed});
async function test(){
 assert.throws(()=>session({automatic:true}));
 assert.throws(()=>session({automatic:true,fixed:{origin:'https://example.com',key}}));
 assert(!session({fixed}).automatic);
 assert(session({fixed}).until<=Date.now()+3600000);
 await assert.rejects(prepare([],true));
 await assert.rejects(prepare(null));
 const all=await prepare(null,true);
 const limited=await prepare([one]);
 const call=(rpc,name,args={})=>rpc({jsonrpc:'2.0',id:1,method:'tools/call',params:{name,arguments:args,automatic:true,allCompleted:true}});
 const ids=async rpc=>(await call(rpc,'list_meetings')).result.structuredContent.items.map(m=>m.meeting_id).sort();
 assert.deepEqual(await ids(all),[two,one].sort());
 assert.deepEqual(await ids(limited),[one]);
 assert((await call(all,'get_transcript',{meeting_id:hidden})).result.isError);
 for(const name of ['list_notes','add_note','get_live_transcript','open_recording'])assert((await call(all,name)).error);
 const dir=path.join(root,'fixtures',future);
 fs.mkdirSync(dir);
 const files=[];
 const add=(name,value='')=>{fs.writeFileSync(path.join(dir,name),value,{flag:'wx'});files.push(name);};
 const drop=name=>{fs.unlinkSync(path.join(dir,name));files.splice(files.indexOf(name),1);};
 try{
  add('pending');add('transcript.txt','00:00:02   Moi   Essai confidentiel');
  assert(!(await ids(all)).includes(future));
  drop('pending');
  assert((await ids(all)).includes(future));
  assert(!(await ids(limited)).includes(future));
  assert((await call(all,'get_transcript',{meeting_id:future})).result.structuredContent.total===1);
  add('.mcp-ignore');
  assert(!(await ids(all)).includes(future));
  assert((await call(all,'get_transcript',{meeting_id:future})).result.isError);
  drop('.mcp-ignore');add('etat.txt','Échec du test');
  assert(!(await ids(all)).includes(future));
 }finally{
  for(const file of files)fs.unlinkSync(path.join(dir,file));
  fs.rmdirSync(dir);
 }
 console.log('PASS dynamic completion, exclusions, failed and pending jobs, read-only and manual isolation');
 const real=Date.now;let time=real(),pin='',saved='';
 Date.now=()=>time;
 try{
  const notify=e=>{if(e.kind==='pin')pin=e.pin;if(e.kind==='save')saved=e.state;};
  const a=auth(origin,config.until,notify,config.fixed);
  const uri='https://chatgpt.com/connector_platform_oauth_redirect';
  const c=a.registration({redirect_uris:[uri],token_endpoint_auth_method:'none'});
  const code_verifier=randomBytes(48).toString('base64url');
  const code_challenge=createHash('sha256').update(code_verifier).digest('base64url');
  const enc=x=>new URLSearchParams(x).toString();
  const client={client_id:c.client_id};
  const html=a.authorize(enc({...client,redirect_uri:uri,state:'demo',response_type:'code',code_challenge,code_challenge_method:'S256'}));
  assert(html.includes('actuelles et futures'));
  const english=a.authorize(enc({...client,redirect_uri:uri,state:'demo-en',response_type:'code',code_challenge,code_challenge_method:'S256'}),true);
  assert(english.includes('current and future meetings')&&english.includes('Allow ChatGPT')&&english.includes('One-time code'));
  const request=html.match(/name="request" value="([^"]+)"/)[1];
  const code=new URL(a.consent(enc({pin,request,accept:'yes'}))).searchParams.get('code');
  let token=a.token(enc({...client,redirect_uri:uri,grant_type:'authorization_code',code,code_verifier}));
  const old=pin;
  for(let n=0;n<6;n++){
   assert(a.valid('Bearer '+token.access_token));time+=16*60000;a.clean();
   assert(!a.valid('Bearer '+token.access_token));
   const grant=enc({...client,grant_type:'refresh_token',refresh_token:token.refresh_token});
   token=a.token(grant);assert.throws(()=>a.token(grant));
  }
  assert(old!==pin&&a.valid('Bearer '+token.access_token));
  const b=auth(origin,config.until,notify,{...config.fixed,saved});
  assert(b.valid('Bearer '+token.access_token));
  time+=31*86400000;b.clean();
  assert.throws(()=>b.token(enc({...client,grant_type:'refresh_token',refresh_token:token.refresh_token})));
  assert.equal(JSON.parse(saved).known.length,0);
  console.log('PASS simulated 96 minutes, PIN rotation, OAuth expiry, refresh, reconnect and 31-day inactivity');
 }finally{Date.now=real;}
}
async function receipts(){
 const input=new (require('node:events').EventEmitter)(),out=[];
 let failed=false,delivered=false;
 const notify=withReceipts(x=>out.push(x),input,()=>{failed=true;},100);
 notify({kind:'save',state:'synthetic'});
 const ready=notify.persisted().then(()=>{delivered=true;});
 await Promise.resolve();assert(!delivered);
 input.emit('line',JSON.stringify({stored:out[0].receipt}));
 await ready;assert(delivered&&!failed);
 notify({kind:'save',state:'synthetic'});
 await assert.rejects(notify.persisted(),/profile unavailable/);assert(failed);
 console.log('PASS profile acknowledgment and interrupted write');
}
receipts().then(test).catch(e=>{console.error(e.message.slice(0,160),e.stack.split('\n')[1]);process.exitCode=1;});
