'use strict';
// Temporary tunnels keep all state in memory. Fixed endpoints can resume a paired
// client only during an explicitly started share, for the exact same issuer.
const {randomBytes,createHash,timingSafeEqual}=require('node:crypto');
const scope='meetings.read';
const random=()=>randomBytes(32).toString('base64url');
function same(a,b){
 if(typeof a!=='string'||typeof b!=='string'||!a||!b)return false;
 const x=Buffer.from(a),y=Buffer.from(b);
 return x.length===y.length&&timingSafeEqual(x,y);
}
function provider(uri){
 if(uri==='https://claude.ai/api/mcp/auth_callback')return 'Claude';
 if(uri==='https://chatgpt.com/connector_platform_oauth_redirect'||/^https:\/\/chatgpt\.com\/connector\/oauth\/[A-Za-z0-9_-]{1,160}$/.test(uri))return 'ChatGPT';
 return null;
}
function fail(error,status=400){const e=new Error('request rejected');e.status=status;e.reason=error;throw e}
function params(raw){
 const data=Object.create(null);
 for(const [k,v] of new URLSearchParams(raw)){
  if(k in data||k.length>80||v.length>4096)fail('invalid_request');
  data[k]=v;
 }
 return data;
}
function page(label,nonce,remember,automatic,english){
 const lang=english?'en':'fr';
 const title=english?'SpokenMark access':'Accès à SpokenMark';
 return '<!doctype html><html lang="'+lang+'"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>'+title+'</title>'+
 '<style>body{background:#f3f6f9;color:#16273a;font:16px/1.5 system-ui;margin:0}main{max-width:415px;margin:6vh auto;background:white;padding:2rem;border:1px solid #d5e0e8;border-radius:20px}h1{font-size:1.55rem;line-height:1.25}b{color:#006861}input,button{box-sizing:border-box;font:inherit;width:100%;border:1px solid #91a6b8;border-radius:8px;padding:.65rem;margin:.5rem 0}button{background:#006861;color:white;cursor:pointer;font-weight:600}button+button{background:white;color:#16273a}small{display:block;color:#546679;margin-bottom:1.2rem}</style>'+
 (english?
 '<main><b>SpokenMark · Read only</b><h1>Allow '+label+' to read '+(automatic?'current and future meetings':'selected meetings')+'?</h1>'+
 '<p>'+label+' can search and read '+(automatic?'all completed transcripts, including future meetings, except MCP exclusions.'+(remember?' Sharing restarts with SpokenMark.':' Sharing ends when you close the terminal.'):'the transcripts selected in SpokenMark for this session.')+' Requested text will leave this PC.'+(remember?' The connection can be reused for 30 days after its last refresh.':'')+'</p>'+
 '<small>Audio, notes and other meetings stay private. Check this address against the session displayed on your PC.</small>':
 '<main><b>SpokenMark · Lecture seule</b><h1>Autoriser '+label+' à lire '+(automatic?'les réunions actuelles et futures':'les réunions sélectionnées')+' ?</h1>'+
 '<p>'+label+' pourra rechercher et lire '+(automatic?'toutes les transcriptions terminées, y compris les futures, sauf celles exclues dans Accès MCP.'+(remember?' Le partage redémarre avec SpokenMark.':' Le partage prend fin à la fermeture du terminal.'):'les transcriptions choisies dans SpokenMark pendant cette session.')+' Les textes consultés quitteront le PC.'+(remember?' La connexion pourra être réutilisée à chaque partage pendant 30 jours après son dernier renouvellement.':'')+'</p>'+
 '<small>Aucun accès aux pistes audio, aux notes ou aux autres réunions. Vérifie que cette adresse correspond à la session affichée sur ton PC.</small>')+
 '<form method="post" action="/consent" autocomplete="off"><input type="hidden" name="request" value="'+nonce+'">'+
 '<label>'+(english?'One-time code shown in SpokenMark':'Code à usage unique affiché par SpokenMark')+'<input autofocus name="pin" maxlength="64" required type="password" autocomplete="one-time-code"></label>'+
 '<button name="accept" value="yes">'+(english?'Allow ':'Autoriser ')+label+'</button><button name="accept" value="no" formnovalidate>'+(english?'Deny':'Refuser')+'</button></form></main></html>';
}
function auth(issuer,deadline,notify,fixed){
 const resource=issuer+'/mcp',meta=issuer+'/.well-known/oauth-protected-resource/mcp';
 const clients=new Map(),pending=new Map(),codes=new Map(),bearers=new Map(),refresh=new Map();
 const digest=t=>createHash('sha256').update(t).digest('base64url');
 const ttl=30*24*3600000;
 const known=new Map();
 if(fixed?.saved){
  const profile=JSON.parse(fixed.saved);
  if(profile.issuer!==issuer||profile.v!==1)throw Error('wrong pairing');
  for(const entry of profile.known){
   const {client,until,access,refreshToken,accessUntil}=entry;
   if(until<=Date.now())continue;
   if(!client.redirect_uris.every(u=>provider(u)===client.client_name&&provider(u)))throw Error('invalid pairing');
   clients.set(client.client_id,client);known.set(client.client_id,entry);
   if(accessUntil>Date.now())bearers.set(access,{until:accessUntil,client});
   if(refreshToken)refresh.set(refreshToken,{until,access,client});
  }
 }
 function save(){
  if(!fixed||fixed.volatile)return;
  notify({kind:'save',state:JSON.stringify({issuer,v:1,known:[...known.values()]}),
   labels:[...new Set([...known.values()].map(e=>e.client.client_name))].sort().join(' et ')});
 }
 function remove(entry){
  bearers.delete(entry.access);refresh.delete(entry.refreshToken);
  known.delete(entry.client.client_id);
 }
 if(fixed?.saved)save();
 let pin,pinUntil,failures=0,blockedUntil=0;
 function rotate(label=''){pin=randomBytes(16).toString('base64url');pinUntil=Date.now()+3600000;notify({kind:'pin',pin,label});}
 rotate();
 function clean(){
  for(const map of [pending,codes,bearers,refresh])for(const [id,v] of map)if(v.until<=Date.now())map.delete(id);
  if(!fixed?.automatic)return;
  if(Date.now()>=pinUntil)rotate();
  let changed=false;
  for(const entry of known.values())if(entry.until<=Date.now()){remove(entry);changed=true;}
  if(changed)save();
  for(const [id,c] of clients)if(!known.has(id)&&c.client_id_issued_at*1000+3600000<Date.now()&&
    ![...pending.values(),...codes.values()].some(t=>t.client===c))clients.delete(id);
 }
 const challenge='Bearer resource_metadata="'+meta+'", scope="'+scope+'"';
 const resourceInfo={resource,authorization_servers:[issuer],scopes_supported:[scope],bearer_methods_supported:['header'],resource_name:'SpokenMark'};
 const oauthInfo={issuer,authorization_endpoint:issuer+'/authorize',token_endpoint:issuer+'/token',registration_endpoint:issuer+'/register',
  response_types_supported:['code'],grant_types_supported:['authorization_code','refresh_token'],token_endpoint_auth_methods_supported:['none','client_secret_basic','client_secret_post'],
  scopes_supported:[scope],code_challenge_methods_supported:['S256'],authorization_response_iss_parameter_supported:true};
 function registration(body){
  clean();
  if(clients.size>=128)fail('temporarily_unavailable',429);
  const uris=body?.redirect_uris;
  if(!Array.isArray(uris)||!uris.length||uris.length>6||uris.some(u=>typeof u!=='string'||u.length>300||!provider(u)||provider(u)!==provider(uris[0])))fail('invalid_redirect_uri');
  const method=body.token_endpoint_auth_method??'client_secret_basic';
  if(!oauthInfo.token_endpoint_auth_methods_supported.includes(method))fail('invalid_client_metadata');
  if(body.grant_types&&(!Array.isArray(body.grant_types)||!body.grant_types.includes('authorization_code')||body.grant_types.some(x=>!oauthInfo.grant_types_supported.includes(x))))fail('invalid_client_metadata');
  const client={client_id:random(),client_id_issued_at:Math.floor(Date.now()/1000),redirect_uris:uris,token_endpoint_auth_method:method,client_name:provider(uris[0]),
    grant_types:body.grant_types||oauthInfo.grant_types_supported,response_types:['code'],scope};
  if(method!=='none'){client.client_secret=random();client.client_secret_expires_at=fixed?0:Math.floor(deadline/1000);}
  const {client_secret,...stored}=client;
  if(client_secret)stored.secretHash=digest(client_secret);
  clients.set(client.client_id,stored);return client;
 }
 function checkTarget(v){
  if(v.resource!==undefined&&v.resource!==resource)fail('invalid_target');
  if(v.scope!==undefined&&v.scope!==scope)fail('invalid_scope');
 }
 function authorize(query,english=false){
  clean();const a=params(query),client=clients.get(a.client_id);
  if(!client||!client.redirect_uris.includes(a.redirect_uri))fail('invalid_request');
  if(a.response_type!=='code'||!a.state||a.code_challenge_method!=='S256'||!/^[A-Za-z0-9_-]{43}$/.test(a.code_challenge||''))fail('invalid_request');
  checkTarget(a);
  if(pending.size>=96)fail('temporarily_unavailable',429);
  const id=random();
  pending.set(id,{client,redirect:a.redirect_uri,state:a.state,challenge:a.code_challenge,until:Date.now()+300000});
  return page(client.client_name,id,!!fixed&&!fixed.volatile,fixed?.automatic,english);
 }
 function consent(raw){
  clean();const data=params(raw),grant=pending.get(data.request);
  if(!grant)fail('invalid_request');
  const target=new URL(grant.redirect);
  target.searchParams.set('iss',issuer);target.searchParams.set('state',grant.state);
  if(data.accept==='no'){
   pending.delete(data.request);target.searchParams.set('error','access_denied');return target.href;
  }
  if(Date.now()<blockedUntil)fail('temporarily_unavailable',429);
  if(data.accept!=='yes'||!same(data.pin?.trim(),pin)){
   if(++failures>=5){blockedUntil=Date.now()+30000;failures=0;}
   fail('access_denied',403);
  }
  failures=0;pending.delete(data.request);rotate(grant.client.client_name);
  const code=random();codes.set(code,{...grant,until:Date.now()+60000});target.searchParams.set('code',code);
  return target.href;
 }
 function token(raw,header){
  clean();const f=params(raw);checkTarget(f);
  let id=f.client_id,secret=f.client_secret;
  if(header){
   if(!/^Basic [a-zA-Z0-9+/]+=*$/i.test(header)||secret!==undefined)fail('invalid_client',401);
   const basic=Buffer.from(header.slice(6),'base64').toString();
   const pos=basic.indexOf(':');if(pos<1||id&&id!==basic.slice(0,pos))fail('invalid_client',401);
   id=basic.slice(0,pos);secret=basic.slice(pos+1);
  }
  const client=clients.get(id),method=client?.token_endpoint_auth_method;
  if(!client||(method==='none'?(!!header||!!secret):((method==='client_secret_basic')!==!!header||(!secret||!same(digest(secret),client.secretHash)))))fail('invalid_client',401);
  if(!client.grant_types.includes(f.grant_type))fail('unsupported_grant_type');
  if(f.grant_type==='authorization_code'){
   const grant=codes.get(f.code);
   if(!grant||grant.client!==client||grant.redirect!==f.redirect_uri||!/^[a-zA-Z0-9._~-]{43,128}$/.test(f.code_verifier||''))fail('invalid_grant');
   if(!same(createHash('sha256').update(f.code_verifier,'ascii').digest('base64url'),grant.challenge))fail('invalid_grant');
   codes.delete(f.code);
  }else if(f.grant_type==='refresh_token'){
   const grant=refresh.get(digest(f.refresh_token||''));
   if(!grant||grant.client!==client)fail('invalid_grant');
   refresh.delete(digest(f.refresh_token));bearers.delete(grant.access);
  }else fail('unsupported_grant_type');
  const canRefresh=client.grant_types.includes('refresh_token');
  const lifetime=canRefresh?900000:3600000;
  const until=fixed?Date.now()+lifetime:Math.min(deadline,Date.now()+lifetime);
  const result={access_token:random(),token_type:'Bearer',scope,expires_in:Math.max(1,Math.floor((until-Date.now())/1000))};
  const access=digest(result.access_token);
  const entry={client,access,accessUntil:until,until:fixed?Date.now()+ttl:deadline};
  if(fixed){
   // A new pairing replaces any previous grant for the same provider.
   for(const old of known.values())if(old.client.client_name===client.client_name)remove(old);
  }
  bearers.set(access,{until,client});
  if(canRefresh){
   result.refresh_token=random();entry.refreshToken=digest(result.refresh_token);
   refresh.set(entry.refreshToken,{client,access,until:entry.until});
  }
  if(fixed){known.set(id,entry);save();}
  notify({kind:'connected',label:client.client_name});return result;
 }
 function valid(h){const match=/^Bearer ([\w-]{43})$/i.exec(h||'');return !!match&&Date.now()<deadline&&bearers.get(digest(match[1]))?.until>Date.now();}
 return {valid,challenge,resourceInfo,oauthInfo,registration,authorize,consent,token,clean};
}
module.exports={auth,fail,scope};
