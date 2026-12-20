from pathlib import Path
import asyncio,os,sys,subprocess as sp, json,base64,hashlib,secrets,re
from urllib.parse import urlparse,parse_qs
here=Path(__file__).resolve().parent
m=here.parent/'mcp'
bin=m/'testbin/MCP/Remote'
sys.path.insert(0,str(m/'sdk'))
dll=os.add_dll_directory(str(m/'sdk/pywin32_system32'))
sys.path.extend(str(m/'sdk'/n) for n in ('win32','win32/lib','Pythonwin'))
from mcp import ClientSession
from mcp.client.streamable_http import streamable_http_client
import httpx
async def run():
    p=sp.Popen([str(bin/'node.exe'),str(here/'sdk-host.cjs')],stdin=sp.PIPE,stdout=sp.PIPE,creationflags=sp.CREATE_NO_WINDOW)
    try:
        address=json.loads(p.stdout.readline())
        base=address['url']
        assert re.fullmatch(r'http://127\.0\.0\.1:\d+',base)
        resource=base+'/mcp'
        callback='https://claude.ai/api/mcp/auth_callback'
        verify=secrets.token_urlsafe(32)
        challenge=base64.urlsafe_b64encode(hashlib.sha256(verify.encode()).digest()).decode().rstrip('=')
        state=secrets.token_hex(16)
        async with httpx.AsyncClient(trust_env=False,follow_redirects=False,timeout=45) as h:
            reg=await h.post(base+'/register',json={'redirect_uris':[callback],'token_endpoint_auth_method':'none'})
            cid=reg.json()['client_id']
            authorize=await h.get(base+'/authorize',params=dict(response_type='code',client_id=cid,state=state,resource=resource,redirect_uri=callback,code_challenge=challenge,code_challenge_method='S256'))
            ticket=re.search(r'name="request" value="([^"]+)"',authorize.text)[1]
            consent=await h.post(base+'/consent',data=dict(pin=address['pin'],request=ticket,accept='yes'),headers={'Origin':base})
            params=parse_qs(urlparse(consent.headers['Location']).query)
            assert params['state']==[state] and params['iss']==[base]
            reply=await h.post(base+'/token',data=dict(grant_type='authorization_code',code=params['code'][0],client_id=cid,code_verifier=verify,redirect_uri=callback,resource=resource))
            h.headers['Authorization']='Bearer '+reply.json()['access_token']
            async with streamable_http_client(resource,http_client=h) as (r,w,session):
                async with ClientSession(r,w) as c:
                    init=await c.initialize()
                    tools=(await c.list_tools()).tools
                    assert len(tools)==5 and all(t.annotations.readOnlyHint for t in tools)
                    ans=await c.call_tool("list_meetings",arguments={})
                    assert not ans.isError and ans.structuredContent['total']==1
                    await c.send_ping()
                    print("Official MCP SDK streamable HTTP",init.protocolVersion,len(tools),"read-only, one meeting, ping OK")
    finally:
        p.stdin.close()
        if p.wait(timeout=8):raise RuntimeError('Test host exit')
asyncio.run(run())
