// Cloudflare Workers Free. One in-memory session. No storage, analytics or logs.
const routes = new Set(['/mcp','/authorize','/consent','/register','/token',
  '/.well-known/oauth-authorization-server','/.well-known/oauth-protected-resource',
  '/.well-known/oauth-protected-resource/mcp']);
const incoming = ['authorization','origin','content-type','mcp-protocol-version'];
const outgoing = ['content-type','content-security-policy','www-authenticate','location',
  'referrer-policy','x-content-type-options','x-frame-options','allow'];
const reject = status => new Response(null,{status,headers:{'Cache-Control':'no-store'}});
const hash = async text => Array.from(new Uint8Array(await crypto.subtle.digest(
  'SHA-256',new TextEncoder().encode(text))),b=>b.toString(16).padStart(2,'0')).join('');

export default {
  async fetch(req,env) {
    const url=new URL(req.url);
    if(url.protocol!=='https:' || !/^spokenmark-[a-f0-9]{16}\.[a-z0-9-]+\.workers\.dev$/.test(url.host)
      || !url.host.startsWith('spokenmark-'+env.KEY_HASH.slice(0,16)+'.'))return reject(403);
    if(url.pathname==='/_echo/connect'){
      const m=/^echo-v1,\s*key\.([\w-]{43})$/.exec(req.headers.get('Sec-WebSocket-Protocol')||'');
      if(req.method!=='GET'||req.headers.get('Upgrade')?.toLowerCase()!=='websocket'||
        req.headers.has('Origin')||url.search||!m||await hash(m[1])!==env.KEY_HASH)return reject(403);
    }else{
      if(!routes.has(url.pathname))return reject(404);
      if(req.headers.has('Upgrade')||!['GET','POST'].includes(req.method))return reject(405);
      if(url.search.length>8192)return reject(414);
    }
    return env.HUB.get(env.HUB.idFromName('session')).fetch(req);
  }
};

export class EchoRelay {
  constructor() {this.pending=new Map();this.socket=null;}
  disconnect(socket) {
    if(socket!==this.socket)return;
    this.socket=null;
    for(const finish of this.pending.values())finish(reject(503));
    try{socket.close(1000,'end');}catch{}
  }
  async fetch(req) {
    const url=new URL(req.url);
    if(url.pathname==='/_echo/connect'){
      const [client,socket]=Object.values(new WebSocketPair());
      socket.accept();
      if(this.socket)this.disconnect(this.socket);
      this.socket=socket;
      socket.addEventListener('close',()=>this.disconnect(socket));
      socket.addEventListener('error',()=>this.disconnect(socket));
      socket.addEventListener('message',e=>{
        if(this.socket!==socket)return;
        try{
          if(e.data==='ping'){socket.send('pong');return;}
          if(typeof e.data!=='string'||e.data.length>4000000)throw Error();
          const msg=JSON.parse(e.data),done=this.pending.get(msg.id);
          if(!done)return;
          const headers=new Headers({'Cache-Control':'private, no-store, max-age=0'});
          for(const k of outgoing)if(typeof msg.headers[k]==='string')headers.set(k,msg.headers[k]);
          done(new Response(msg.body||null,{status:msg.status,headers}));
        }catch{this.disconnect(socket);}
      });
      return new Response(null,{status:101,webSocket:client,headers:{'Sec-WebSocket-Protocol':'echo-v1'}});
    }
    const socket=this.socket;
    if(!socket)return reject(503);
    if(this.pending.size>=16)return reject(429);
    const headers={};
    for(const k of incoming)if(req.headers.has(k))headers[k]=req.headers.get(k);
    if(JSON.stringify(headers).length>12000)return reject(431);
    let body='';
    if(req.body){
      const size=Number(req.headers.get('content-length'));
      if(!Number.isSafeInteger(size)||size>32768)return reject(413);
      let bytes=0;
      const decoder=new TextDecoder('utf-8',{fatal:true});
      try{
        for await(const b of req.body){
          if((bytes+=b.byteLength)>32768)return reject(413);
          body+=decoder.decode(b,{stream:true});
        }
        body+=decoder.decode();
      }catch{return reject(400);}
    }
    if(socket!==this.socket)return reject(503);
    if(this.pending.size>=16)return reject(429);
    const id=crypto.randomUUID();
    return new Promise(resolve=>{
      const done=response=>{clearTimeout(timer);this.pending.delete(id);resolve(response);};
      const timer=setTimeout(()=>done(reject(504)),95000);
      this.pending.set(id,done);
      try{socket.send(JSON.stringify({id,method:req.method,path:url.pathname+url.search,headers,body}));}
      catch{this.disconnect(socket);}
    });
  }
}
