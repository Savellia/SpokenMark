'use strict';
// A fresh local browser + test-only gateway. No user profile, meetings, or live callbacks.
const {chromium}=require('playwright');
const {randomBytes,createHash}=require('node:crypto');
const assert=require('node:assert/strict');
const path=require('node:path');
const {serverFor}=require(path.join(__dirname,'stage','gateway.cjs'));
const old=process.argv.includes('--before');
const browserName=process.argv.includes('--edge')?'msedge':'chrome';
async function test(){
 let current,submitted;
 const {server,bind}=serverFor(async()=>{throw Error('No backend');},Date.now()+120000,e=>{if(e.kind==='pin')current=e.pin;});
 await new Promise(ok=>server.listen(0,'127.0.0.1',ok));
 const base='http://127.0.0.1:'+server.address().port;
 bind(base);
 // Record only simulated headers. Redirect to a local sink instead of contacting any provider.
 server.prependListener('request',(req,res)=>{
  if(req.url!=='/consent')return;
  const head=res.writeHead;
  res.writeHead=function(status,headers){
   submitted={status,origin:req.headers.origin,referrer:req.headers.referer,location:headers?.Location};
   if(status===303)headers={Location:base+'/test-complete'};
   return head.call(this,status,headers);
  };
 });
 let browser;
 try{
  browser=await chromium.launch({channel:browserName,headless:true,args:['--disable-background-networking','--no-proxy-server','--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1']});
  const page=await browser.newPage({serviceWorkers:'block'});
  page.setDefaultTimeout(7500);
  await page.route('**/*',r=>new URL(r.request().url()).origin===base?r.continue():r.abort());
  const post=async(p,data,form=false)=>fetch(base+p,{method:'POST',headers:{'content-type':form?'application/x-www-form-urlencoded':'application/json'},body:form?new URLSearchParams(data):JSON.stringify(data)});
  async function flow(redirect_uri,deny=false){
   const {client_id}=await (await post('/register',{redirect_uris:[redirect_uri],token_endpoint_auth_method:'none'})).json();
   const code_verifier=randomBytes(48).toString('base64url');
   const code_challenge=createHash('sha256').update(code_verifier).digest('base64url');
   const state=randomBytes(24).toString('base64url');
   const params=new URLSearchParams({response_type:'code',client_id,redirect_uri,resource:base+'/mcp',state,code_challenge,code_challenge_method:'S256',scope:'meetings.read'});
   const view=await page.goto(base+'/authorize?'+params);
   assert.equal(view.status(),200);
   const pin=current;
   if(!deny)await page.locator('input[name=pin]').fill(pin);
   submitted=null;
   const posted=page.waitForResponse(r=>r.url()===base+'/consent');
   await page.locator(deny?'button[value=no]':'button[value=yes]').click();
   const response=await posted;
   const {status,origin,referrer,location}=submitted;
   console.log(browserName,new URL(redirect_uri).host,deny?'deny':'approve','policy='+view.headers()['referrer-policy'],'origin='+(origin===base?'same':origin==='null'?'null':'other'),'HTTP '+status);
   if(old){assert.equal(status,403);assert.equal(origin,'null');assert.equal((await response.json()).error,'invalid_origin');return;}
   assert.equal(status,303);assert.equal(origin,base);
   assert(!referrer||referrer===base+'/');
   assert.equal(response.headers()['referrer-policy'],'no-referrer');
   const url=new URL(location);
   assert.equal(url.origin+url.pathname,redirect_uri);
   assert.equal(url.searchParams.get('iss'),base);assert.equal(url.searchParams.get('state'),state);
   if(deny){assert.equal(url.searchParams.get('error'),'access_denied');assert(!url.searchParams.has('code'));assert.equal(pin,current);return;}
   assert.notEqual(current,pin);
   const result=await post('/token',{grant_type:'authorization_code',code:url.searchParams.get('code'),code_verifier,client_id,redirect_uri,resource:base+'/mcp'},true);
   assert.equal(result.status,200);assert.equal((await result.json()).scope,'meetings.read');
  }
  await flow('https://chatgpt.com/connector_platform_oauth_redirect');
  if(!old){
   await flow('https://chatgpt.com/connector/oauth/synthetic_cb');
   await flow('https://claude.ai/api/mcp/auth_callback');
   await flow('https://chatgpt.com/connector_platform_oauth_redirect',true);
  }
  console.log(old?'Reproduced original failure':'PASS consent form, callbacks, PKCE exchange and refusal');
 }finally{if(browser)await browser.close();server.closeAllConnections();server.close();}
}
test().catch(e=>{console.error(e.name,e.message.split('\n')[0].slice(0,200),e.stack.split('\n').filter(l=>l.includes('at flow')).slice(0,1));process.exitCode=1;});
