'use strict';
// A separate, explicitly started alternative to the managed desktop tunnel.
const {prepare,serverFor}=require('./gateway.cjs');
const readline=require('node:readline');
function endpoint(value){
 const url=new URL(value);
 if(url.protocol!=='https:'||value!==url.origin||!url.hostname.includes('.')||
    url.hostname.endsWith('.local')||url.port||url.username||url.password)throw Error('Use an HTTPS origin without a path');
 return url.origin;
}
async function create(origin,notify){
 const target=endpoint(origin);
 const rpc=await prepare(null,true);
 const gateway=serverFor(rpc,Number.MAX_SAFE_INTEGER,notify,{automatic:true,volatile:true});
 gateway.bind(target);
 return gateway.server;
}
async function main(){
 const [flag,origin,...extra]=process.argv.slice(2);
 if(flag!=='--all-completed'||!origin||extra.length||!process.stdin.isTTY||!process.stdout.isTTY)
   throw Error('Run interactively: node selfhost.cjs --all-completed https://your-host');
 let pin;
 const server=await create(origin,m=>{if(m.kind==='pin')pin=m.pin;});
 server.on('error',()=>{console.error('Cannot open loopback port 8787');process.exit(1);});
 server.listen(8787,'127.0.0.1',()=>{
  console.log('SpokenMark at '+endpoint(origin)+'/mcp · read-only · all completed and future transcripts except MCP exclusions.');
  console.log('Press Enter for a one-time pairing code. Ctrl+C ends this session and its authorizations.');
  const terminal=readline.createInterface({input:process.stdin,output:process.stdout});
  terminal.on('line',()=>console.log(pin));
  terminal.on('close',()=>process.exit(0));
  terminal.on('SIGINT',()=>process.exit(0));
 });
}
if(require.main===module)main().catch(()=>{console.error('Check the HTTPS origin and run in a terminal with --all-completed.');process.exitCode=1;});
else module.exports={create,endpoint};
