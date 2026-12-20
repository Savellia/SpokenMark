'use strict';
// No authentication, cloud deployment, or real profiles. Only npm --offline and a dry run.
const assert=require('node:assert/strict');
const fs=require('node:fs'),path=require('node:path');
const demo=process.argv[2]==='--ui';
const api=require(demo?'./setup.cjs':'./stage/setup.cjs');
const hash=demo?process.argv[3]:'f'.repeat(64),name='spokenmark-'+hash.slice(0,16);
const host='https://'+name+'.demo.workers.dev';
const cache=path.join(process.env.LOCALAPPDATA,'npm-cache');
const login='https://dash.cloudflare.com/oauth2/auth?'+new URLSearchParams({
 response_type:'code',client_id:'test',state:'test',code_challenge:'test',code_challenge_method:'S256',
 redirect_uri:'http://localhost:8976/oauth/callback',scope:'account:read user:read workers_scripts:write offline_access'
});
const accounts=[{name:'Démo A',id:'a'.repeat(32)},{name:'Démo B',id:'b'.repeat(32)}];
function runner(type,steps){
 let retry=false;
 return async(file,args,options,signal,timeout,onLine)=>{
  const {env,cwd}=options;
  assert.equal(env.XDG_CONFIG_HOME,cwd);assert(!env.CLOUDFLARE_API_TOKEN);
  const op=args[0];steps.push(op);
  if(op==='ci'){
   if(type==='offline')return api.execute(file,[...args,'--offline','--cache',cache],options,signal,timeout);
   if(type==='fail')return {code:1};
   return {code:0};
  }
  if(op==='login'){
   assert(args.includes('--browser=false'));
   onLine('Visit this link to authenticate: '+login);
   if(demo)await new Promise(ok=>setTimeout(ok,600));
   return {code:0};
  }
  if(op==='logout')return {code:0};
  if(op==='whoami')return {code:0,output:JSON.stringify({loggedIn:true,accounts:type==='multiple'?accounts:accounts.slice(0,1)})};
  assert.equal(op,'deploy');
  assert.equal(env.CLOUDFLARE_ACCOUNT_ID,accounts[type==='multiple'?1:0].id);
  if(type==='multiple'&&!retry){
   retry=true;
   return {code:1,output:'',errors:'https://dash.cloudflare.com/'+accounts[1].id+'/workers/onboarding'};
  }
  if(type==='offline'){
   const response=await api.execute(file,[...args,'--dry-run'],options,signal,timeout);
   if(response.code!==0)throw Error('Wrangler dry run failed');
   assert.match(response.output,/dry-run/);
  }
  fs.appendFileSync(env.WRANGLER_OUTPUT_FILE_PATH,JSON.stringify({type:'deploy',worker_name:name,targets:[host]})+'\n');
  return {code:0};
 };
}
async function test(){
 const dir=path.resolve(__dirname,'../gui-setup');
 fs.mkdirSync(dir,{recursive:true});
 process.env.LOCALAPPDATA=fs.mkdtempSync(path.join(dir,'mock-'));
 const base=path.join(process.env.LOCALAPPDATA,'SpokenMark','RemoteShare');
 fs.mkdirSync(base,{recursive:true});
 assert.equal(api.loginLink('Visit: '+login),login);
 assert(!api.loginLink(login.replace('dash.cloudflare.com','dash.cloudflare.com.invalid')));
 assert(!api.loginLink(login.replace('8976','8977')));
 assert(!api.loginLink(login.replace('offline_access','other_scope')));
 for(const type of ['fail','cancel','multiple','single',...(process.argv.includes('--offline')?['offline']:[])]){
  const steps=[],events=[];
  const controller=new AbortController();
  const ui={
   send:event=>{events.push(event.kind);if(type==='cancel'&&event.kind==='browser')controller.abort();},
   ask:async event=>{events.push(event.kind);if(event.kind==='choose'){assert.equal(event.items.length,2);return 1;}return 0;}
  };
  const result=await api.setup(hash,ui,controller.signal,runner(type,steps));
  assert.equal(result,type==='fail'?'prepare':type==='cancel'?'cancel':'done',type+' '+steps.join(' '));
  if(type==='fail'||type==='cancel')assert(!steps.includes('deploy'));
  else{
   assert.equal(fs.readFileSync(path.join(base,'endpoint.txt'),'utf8'),host);
   assert.equal(steps.at(-1),'logout');
   assert.equal(events.includes('choose'),type==='multiple');
   assert.equal(events.includes('domain'),type==='multiple');
  }
  assert(!fs.readdirSync(base).some(p=>p.startsWith('installation-')));
  console.log('PASS',type,events.join(' '));
 }
}
if(demo)api.main(hash,runner('multiple',[]));
else test().catch(e=>{console.error(e.message);process.exitCode=1;});
