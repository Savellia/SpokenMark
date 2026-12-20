'use strict';
// Separate, user-triggered installer. The PC secret never enters this process.
const fs=require('node:fs');
const {join,dirname,resolve}=require('node:path');
const {spawn}=require('node:child_process');
const {stripVTControlCharacters}=require('node:util');
const readline=require('node:readline');
const version='4.176.0';
function configuration(hash){
 if(!/^[a-f0-9]{64}$/.test(hash))throw Error('Empreinte invalide.');
 return {
  name:'spokenmark-'+hash.slice(0,16),main:'./worker.mjs',compatibility_date:'2025-11-25',
  workers_dev:true,preview_urls:false,observability:{enabled:false},
  vars:{KEY_HASH:hash},durable_objects:{bindings:[{name:'HUB',class_name:'EchoRelay'}]},
  migrations:[{tag:'v1',new_sqlite_classes:['EchoRelay']}]
 };
}
function address(log,name){
 const entries=log.split(/\r?\n/).filter(Boolean).map(s=>JSON.parse(s));
 const deploy=entries.findLast(v=>v.type==='deploy'&&v.worker_name===name);
 for(const target of deploy?.targets||[]){
  const value=String(target).replace(/^https:\/\//,'').replace(/\/$/,'');
  if(value.startsWith(name+'.')&&/^spokenmark-[a-f0-9]{16}\.[a-z0-9-]{1,63}\.workers\.dev$/.test(value))return 'https://'+value;
 }
 throw Error('Adresse introuvable. Vérifie que le sous-domaine workers.dev de ce compte est actif.');
}
function project(dir,hash){
 const cfg=configuration(hash);
 fs.copyFileSync(join(__dirname,'worker.mjs'),join(dir,'worker.mjs'));
 fs.writeFileSync(join(dir,'wrangler.json'),JSON.stringify(cfg,null,2));
 return cfg;
}
// Pass only fixed status codes, account labels and validated Cloudflare URLs
// over the private pipe. Never forward raw CLI output or OAuth credentials.
const requiredScopes=['account:read','user:read','workers_scripts:write'];
function loginLink(text){
 const raw=stripVTControlCharacters(text).match(/https:\/\/dash\.cloudflare\.com\/oauth2\/auth\?[^\s<>"']+/)?.[0];
 if(!raw||raw.length>4096)return;
 const url=new URL(raw),q=url.searchParams;
 if(q.get('response_type')!=='code'||!q.get('state')||!q.get('client_id')||!q.get('code_challenge')||
    q.get('redirect_uri')!=='http://localhost:8976/oauth/callback'||q.get('code_challenge_method')!=='S256')return;
 const scopes=new Set((q.get('scope')||'').split(' '));
 if(!requiredScopes.every(s=>scopes.has(s))||[...scopes].some(s=>s!=='offline_access'&&!requiredScopes.includes(s)))return;
 return url.href;
}
function execute(script,args,options,signal,timeout,onLine){
 return new Promise((resolve,reject)=>{
  const child=spawn(process.execPath,[script,...args],{...options,stdio:['ignore','pipe','pipe'],
   windowsHide:true,shell:false,signal,timeout});
  let output='',errors='',error;
  child.once('error',e=>{error=e;});
  for(const stream of [child.stdout,child.stderr]){
   const lines=readline.createInterface({input:stream,crlfDelay:Infinity});
   lines.on('line',line=>{
    if(stream===child.stdout)output=(output+line+'\n').slice(-262144);
    else errors=(errors+line+'\n').slice(-65536);
    if(onLine)onLine(line);
   });
  }
  child.once('close',code=>error?reject(error):resolve({code,output,errors}));
 });
}
async function setup(hash,ui,signal,run=execute){
 const base=process.env.SPOKENMARK_PROFILE||join(process.env.LOCALAPPDATA,'SpokenMark','RemoteShare');
 if(fs.lstatSync(base).isSymbolicLink())throw Error('profile');
 const cfg=configuration(hash);
 const dir=fs.mkdtempSync(join(base,'installation-'));
 const env={};
 for(const k of ['SystemRoot','WINDIR','TEMP','TMP','LOCALAPPDATA','APPDATA','SystemDrive','COMSPEC','PROCESSOR_ARCHITECTURE','ProgramFiles','PATHEXT','Path','USERDOMAIN','USERNAME','LANG'])if(process.env[k])env[k]=process.env[k];
 const result=join(dir,'result.jsonl');
 Object.assign(env,{DO_NOT_TRACK:'1',NO_COLOR:'1',WRANGLER_SEND_METRICS:'false',WRANGLER_SEND_ERROR_REPORTS:'false',
  WRANGLER_HIDE_BANNER:'true',WRANGLER_NO_SKILLS_UPDATE_PROMPTS:'true',WRANGLER_OUTPUT_FILE_PATH:result,
  XDG_CONFIG_HOME:dir,XDG_CACHE_HOME:dir,HOME:dir,USERPROFILE:dir});
 // Run the pinned CLI entry point directly so cancellation stops the actual process.
 const cli=join(dir,'node_modules','wrangler','wrangler-dist','cli.js');
 const npm=join(process.env.ProgramFiles,'nodejs','node_modules','npm','bin','npm-cli.js');
 const options={env,cwd:dir};
 let phase='prepare',warn=false,loginStarted=false;
 function step(next){phase=next;ui.send({kind:next});}
 function check(){if(signal.aborted)throw Error('cancel');}
 async function command(file,args,timeout,onLine){
  check();
  const reply=await run(file,args,options,signal,timeout,onLine);
  check();return reply;
 }
 try{
  step('prepare');
  if(!fs.existsSync(npm)){phase='npm';throw Error();}
  fs.writeFileSync(join(dir,'package.json'),JSON.stringify({private:true,dependencies:{wrangler:version}}));
  fs.copyFileSync(join(__dirname,'setup-lock.json'),join(dir,'package-lock.json'));
  const install=await command(npm,['ci','--no-fund','--no-audit','--ignore-scripts','--registry=https://registry.npmjs.org'],900000);
  if(install.code!==0)throw Error();
  project(dir,hash);
  step('login');
  let opened=false;
  loginStarted=true;
  const login=await command(cli,['login','--browser=false','--scopes',...requiredScopes],300000,line=>{
   if(opened||signal.aborted)return;
   const url=loginLink(line);
   if(url){opened=true;ui.send({kind:'browser',url});}
  });
  if(login.code!==0||!opened)throw Error();
  step('accounts');
  const who=await command(cli,['whoami','--json'],60000);
  if(who.code!==0)throw Error();
  const info=JSON.parse(who.output);
  if(!info.loggedIn||!Array.isArray(info.accounts))throw Error();
  const accounts=info.accounts.filter(a=>/^[a-f0-9]{32}$/i.test(a.id));
  if(!accounts.length)throw Error();
  const index=accounts.length===1?0:await ui.ask({kind:'choose',items:accounts.map(a=>
    String(a.name||'Cloudflare').replace(/[\p{C}]/gu,' ').slice(0,100)+' · '+a.id.slice(-6))});
  if(!Number.isInteger(index)||!accounts[index])throw Error();
  env.CLOUDFLARE_ACCOUNT_ID=accounts[index].id;
  const onboarding='https://dash.cloudflare.com/'+env.CLOUDFLARE_ACCOUNT_ID+'/workers/onboarding';
  while(true){
   step('deploy');
   const deploy=await command(cli,['deploy','--config','wrangler.json'],180000);
   if(deploy.code===0)break;
   if(!(deploy.output+deploy.errors).includes(onboarding))throw Error();
   // Only the owner can reserve their account-wide workers.dev subdomain.
   await ui.ask({kind:'domain',url:onboarding});
  }
  phase='address';
  const url=address(fs.readFileSync(result,'utf8'),cfg.name);
  const receipt=join(dir,'address.txt');
  fs.writeFileSync(receipt,url);
  fs.renameSync(receipt,join(base,'endpoint.txt'));
 }catch{
  return signal.aborted?'cancel':phase;
 }finally{
  ui.send({kind:'cleanup'});
  if(loginStarted){
   try{
    const logout=await run(cli,['logout'],options,undefined,20000);
    if(logout.code!==0)warn=true;
   }catch{warn=true;}
  }
  if(dirname(resolve(dir))===resolve(base)&&!fs.lstatSync(dir).isSymbolicLink()){
   try{fs.rmSync(dir,{recursive:true,maxRetries:4,retryDelay:200});}catch{warn=true;}
  }
  if(warn)ui.send({kind:'warning'});
 }
 return 'done';
}
function main(hash,run=execute){
 const input=readline.createInterface({input:process.stdin,crlfDelay:Infinity});
 const controller=new AbortController();
 let waiting=null,started=false;
 const send=event=>{if(process.stdout.writable)process.stdout.write(JSON.stringify(event)+'\n');};
 function cancel(){controller.abort();if(waiting)waiting(-1);}
 function ask(event){
  if(controller.signal.aborted)return Promise.reject(Error());
  return new Promise((resolve,reject)=>{
   const timer=setTimeout(cancel,600000);
   waiting=choice=>{clearTimeout(timer);waiting=null;if(choice<0)reject(Error());else resolve(choice);};
   send(event);
  });
 }
 process.stdout.on('error',cancel);
 input.on('close',cancel);
 input.on('line',line=>{
  if(line==='cancel')return cancel();
  if(waiting&&/^\d{1,6}$/.test(line))return waiting(Number(line));
  if(started||line!=='start')return;
  started=true;
  setup(hash,{send,ask},controller.signal,run).catch(()=>'profile').then(result=>{
   send({kind:'end',result});
   process.exitCode=result==='done'?0:1;
   input.close();process.stdin.unref();
  });
 });
}
if(require.main===module)main(process.argv[2]);
else module.exports={configuration,address,project,loginLink,setup,execute,main};
