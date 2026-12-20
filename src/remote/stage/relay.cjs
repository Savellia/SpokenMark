'use strict';
const http=require('node:http');
const {createHash}=require('node:crypto');
const routes=new Set(['/mcp','/authorize','/consent','/register','/token',
 '/.well-known/oauth-authorization-server','/.well-known/oauth-protected-resource',
 '/.well-known/oauth-protected-resource/mcp']);
function target(config){
 if(!/^[\w-]{43}$/.test(config.key))throw Error('key');
 const hash=createHash('sha256').update(config.key).digest('hex');
 if(!/^https:\/\/(?:spokenmark|echolocal)-[a-f0-9]{16}\.[a-z0-9-]+\.workers\.dev$/.test(config.origin)||
  !['spokenmark','echolocal'].some(prefix=>config.origin.startsWith('https://'+prefix+'-'+hash.slice(0,16)+'.')))throw Error('host');
 return new URL(config.origin);
}
// Only the current local gateway and known MCP/OAuth routes can be addressed.
function forward(origin,port,m,respond){
 const invalid=status=>respond({id:m.id,status,headers:{},body:''});
 if(!['GET','POST'].includes(m.method)||typeof m.path!=='string'||
   !routes.has(m.path.split('?')[0])||m.path.length>8400||/[\r\n\\#]/.test(m.path)||
   typeof m.body!=='string'||Buffer.byteLength(m.body)>32768||m.method==='GET'&&m.body)return invalid(400);
 const headers={host:origin.host,'x-forwarded-proto':'https','content-length':Buffer.byteLength(m.body)};
 for(const k of ['authorization','content-type','origin','mcp-protocol-version']){
   if(typeof m.headers?.[k]==='string')headers[k]=m.headers[k];
 }
 try{
  const req=http.request({hostname:'127.0.0.1',port,path:m.path,method:m.method,headers,agent:false},res=>{
   let body='';
   res.setEncoding('utf8');
   res.on('data',chunk=>{body+=chunk;if(body.length>3500000)res.destroy();});
   res.on('end',()=>respond({id:m.id,status:res.statusCode,headers:res.headers,body}));
   res.on('error',()=>invalid(502));
  });
  req.on('error',()=>invalid(502));
  req.setTimeout(94000,()=>req.destroy());req.end(m.body);
 }catch{invalid(400);}
}
function attach(config,port,onDisconnect){
 const origin=target(config);
 return new Promise((ok,no)=>{
  const ws=new WebSocket('wss://'+origin.host+'/_echo/connect',['echo-v1','key.'+config.key]);
  let ready=false,pong=Date.now();
  const fail=()=>{
   clearInterval(timer);clearTimeout(timeout);
   if(ready){ready=false;onDisconnect();}else no(Error('offline'));
  };
  const timeout=setTimeout(()=>{fail();ws.close();},20000);
  const timer=setInterval(()=>{
   if(ws.readyState!==1||Date.now()-pong>70000)return fail();
   ws.send('ping');
  },25000);
  ws.onclose=ws.onerror=fail;
  ws.onopen=()=>{
   if(ws.protocol!=='echo-v1'){fail();ws.close();return;}
   clearTimeout(timeout);ready=true;ok();
  };
  ws.onmessage=e=>{
   if(e.data==='pong'){pong=Date.now();return;}
   if(typeof e.data!=='string'||e.data.length>260000)return fail();
   let request;
   try{request=JSON.parse(e.data);}catch{return fail();}
   if(!/^[a-f0-9-]{36}$/.test(request?.id))return fail();
   forward(origin,port,request,r=>{if(ready&&ws.readyState===1)ws.send(JSON.stringify(r));});
  };
 });
}
module.exports={target,forward,attach};
