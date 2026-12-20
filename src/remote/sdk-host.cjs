const {prepare,serverFor}=require('../mcp/testbin/MCP/Remote/gateway.cjs');
async function load(){
 const rpc=await prepare(['Teams_2026-12-18_09-10-11-222']);
 let pin;
 const {server,bind}=serverFor(rpc,Date.now()+90000,e=>{if(e.kind==='pin')pin=e.pin});
 server.listen(0,'127.0.0.1',()=>{const url='http://127.0.0.1:'+server.address().port;bind(url);console.log(JSON.stringify({pin,url}));});
 process.stdin.resume();process.stdin.once('end',()=>process.exit(0));
}load();
