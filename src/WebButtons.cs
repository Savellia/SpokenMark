using System;
internal static class WebButtons {
#if FIXTURE
 const string origin="location.protocol==='file:'";
#else
 const string origin=@"location.protocol==='https:' && location.port==='' && (meet?
  location.hostname==='meet.google.com' && /^\/[a-z]{3}-[a-z]{4}-[a-z]{3}\/?$/.test(location.pathname):
  ['teams.microsoft.com','teams.live.com','teams.cloud.microsoft','teams.microsoft.us'].includes(location.hostname))";
#endif
 static readonly string meet=Build("true"),teams=Build("false");
 internal static string Expression(string service){return service=="Meet"?meet:teams;}
 static string Build(string mode){return @"(()=>{
'use strict';
const meet=SERVICE;
if(window!==top || !ORIGIN) return 'outside';
const clean=x=>(x||'').normalize('NFKC').toLowerCase().trim().replace(/\s+/g,' ').replace(/’/g,""'"");
const strip=x=>x.replace(/\s*[\[(]?\s*(?:ctrl|control|contrôle)\s*\+\s*(?:(?:shift|maj|majuscule)\s*\+\s*)?[a-z]\s*[\])]?\s*$/,'').trim();
const open=new Set(['mute microphone','mute mic','mute my mic','mute my microphone','mute your microphone','turn off microphone','turn microphone off','turn off mic','mute your mic','désactiver le microphone','désactiver le micro','désactiver mon micro','couper le micro','couper le microphone','couper le son du micro','désactiver le son du microphone','désactiver le son du micro']);
const muted=new Set(['unmute microphone','unmute mic','unmute my mic','unmute your microphone','turn on microphone','turn microphone on','turn on mic','unmute your mic','unmute my microphone','activer le microphone','activer le micro','réactiver le micro','réactiver le microphone','réactiver le son du micro','activer mon micro','réactiver le son du microphone','activer le son du micro','unmute','réactiver le son','activer le son']);
const exits=new Set(['leave call','leave meeting','hang up',""quitter l'appel"",'raccrocher','quitter la réunion','quitter la visioconférence']);
const stableMic=/^(?:microphone-button|mic-button|toggle-mute|mute-button|call-control-microphone|microphone|call-mute-button)$/;
const stableExit=/^(?:hangup-button|call-hangup|leave-call-button|call-end-button|end-call-button)$/;
const info=globalThis.__smMic||(globalThis.__smMic={rev:0,mic:null,exit:null});
let mic=null,exit=null,value='?',bad=false,num=0;
for(const el of document.querySelectorAll('button,[role=""button""],[role=""switch""][data-is-muted]')){
 if(++num>1500)return 'overflow';
 const attr=n=>el.getAttribute(n)||'';
 const ids=[el.id,attr('data-tid')].map(clean);
 const known=ids.some(x=>stableMic.test(x));
 const labels=[attr('aria-label'),attr('title'),attr('data-tooltip'),attr('data-tooltip-text')].filter(s=>s.length>0&&s.length<=180).map(clean);
 const leave=ids.some(x=>stableExit.test(x))||labels.some(s=>exits.has(strip(s))||(!meet&&['leave','quitter'].includes(strip(s))));
 let action='';
 for(const text of labels){
  const key=strip(text);
  let bit='';
  if(muted.has(key))bit='0';
  if(open.has(key))bit='1';
  if(['mute','couper le son','désactiver le son'].includes(key)&&(known||(meet?/(?:ctrl|control)\s*\+\s*d[\]) ]*$/.test(text):/(?:shift|maj)\s*\+\s*m[\]) ]*$/.test(text))))bit='1';
  if(bit)action=action&&action!==bit?'?':bit;
 }
 if(!leave&&!action&&!known)continue;
 if(el.closest('[hidden],[aria-hidden=""true""],[inert]')||el.getClientRects().length===0||getComputedStyle(el).visibility!=='visible')continue;
 const disabled=el.disabled||attr('aria-disabled')==='true';
 if(leave){
  if(exit||disabled||action||known)bad=true;
  exit=el;continue;
 }
 if(mic||disabled||!action)bad=true;
 mic=el;
 value=action||'?';
 if(el.hasAttribute('data-is-muted')&&attr('data-is-muted')!==(value==='0'?'true':'false'))bad=true;
}
if(!info.observer)info.observer=new MutationObserver(records=>{if(records.length)info.rev++;});
if(info.observer.takeRecords().length)info.rev++;
if(info.mic!==mic||info.exit!==exit){
 info.rev++;
 info.observer.disconnect();info.mic=mic;info.exit=exit;
 for(const el of [mic,exit])if(el)info.observer.observe(el,{attributes:true,attributeFilter:['aria-label','aria-pressed','aria-disabled','disabled','data-is-muted','hidden','aria-hidden','title','data-tooltip','data-tooltip-text']});
}
return [exit?(bad||!mic?'?':value):'-',info.rev,document.hidden?'H':document.hasFocus()?'F':'B',mic?'M':'-',exit?'E':'-'].join('|');
})()".Replace("SERVICE",mode).Replace("ORIGIN","("+origin+")");}
}
