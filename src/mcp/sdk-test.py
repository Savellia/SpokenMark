from pathlib import Path
import asyncio,sys
here=Path(__file__).parent.resolve()
sys.path.insert(0,str(here/'sdk'))
import os
dll_dir=os.add_dll_directory(str(here/'sdk'/'pywin32_system32'))
sys.path.extend(str(here/'sdk'/n) for n in ('win32','win32/lib','Pythonwin'))
from mcp import ClientSession,StdioServerParameters
from mcp.client.stdio import stdio_client
async def run():
    p=StdioServerParameters(command=str(here/'testbin'/'SpokenMark-MCP.exe'),args=['--stdio'])
    async with stdio_client(p) as (r,w):
        async with ClientSession(r,w) as c:
            response=await c.initialize()
            tools=(await c.list_tools()).tools
            assert len(tools)==8 and all(t.annotations.readOnlyHint for t in tools)
            print(response.protocolVersion,response.serverInfo.name,len(tools))
            q=await c.call_tool("list_meetings",arguments={"source":"Teams"})
            assert not q.isError and q.structuredContent['total']==1
            q=await c.call_tool('search_semantic',arguments={'query':'Quel est le retard de lancement du produit ?','limit':2})
            assert not q.isError and q.structuredContent['items'][0]['segment']['index']==1
            await c.send_ping()
            print('SDK OK')
asyncio.run(run())
