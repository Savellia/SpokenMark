'use strict';
const mod=require('./gateway.cjs');
const rl=require('node:readline').createInterface({input:process.stdin});
rl.once('line',async line=>{
 const config=JSON.parse(line);
 const {fixed,until,automatic}=mod.session(config);
 const rpc=await mod.prepare(config.meetings,automatic);
 const notify=e=>process.stdout.write(JSON.stringify(e)+'\n');
 const {server,bind}=mod.serverFor(rpc,until,notify,fixed);
 const url=fixed?require('./relay.cjs').target(fixed).origin:'https://spokenmark-test-only.trycloudflare.com';
 server.listen(0,'127.0.0.1',()=>{bind(url);notify({kind:'ready',url:url+'/mcp',automatic});});
});
rl.once('close',()=>process.exit(0));
