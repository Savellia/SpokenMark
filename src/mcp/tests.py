from pathlib import Path
import subprocess as sp,json,os,sys,datetime,time,shutil,wave,ctypes
from contextlib import contextmanager
wd=Path(__file__).resolve().parent
bin=wd/'testbin'
root=bin/'fixtures'
def sample(id):
    d=root/id
    d.mkdir(exist_ok=True,parents=True)
    return d
id1='Teams_2026-12-18_09-10-11-222'
id2='Meet_2026-12-19_10-20-30-333'
id3='Manuel_2026-12-20_07-05-55'
id4='Teams_2026-12-19_09-09-10-011'
d=sample(id1)
(d/'transcript.srt').write_text("""1
00:00:02,350 --> 00:00:05,700
Moi   Le budget du projet a été approuvé.

2
00:00:06,000 --> 00:00:12,000
Participants   We have to postpone the product launch until next week.

3
00:00:14,210 --> 00:00:18,200
Moi   Les vacances à la mer sont confirmées.
La météo est bonne.

4
00:00:19,000 --> 00:00:19,700
Participants   I will forward the new invoice tomorrow.
""",encoding='utf-8-sig')
with wave.open(str(d/'mix.wav'),'wb') as w:
    w.setparams((1,2,16000,0,'NONE',''))
    w.writeframes(bytes(32000*20))
m=sample(id2)
(m/'transcript.txt').write_text("00:00:01   Participants   Let's approve the project budget today.\n\n00:00:03   Moi   Please schedule an interview with the applicant.",encoding='utf-8-sig')
a=sample(id3)
(a/'brouillon.txt').write_text('00:00:47   Moi   En cours de préparation.',encoding='utf-8-sig')
(a/'pending').touch()
(a/'etat.txt').write_text("Direct • Moi • 53 % • GPU",encoding='utf-8')
e=sample(id4)
(e/'transcript.txt').write_text("00:00:01   Moi   Secret de test",encoding='utf-8')
(e/'.mcp-ignore').touch()
count=0
class Mcp:
    def __init__(self,*args):
        self.p=sp.Popen([str(bin/'SpokenMark-MCP.exe'),*args],stdin=sp.PIPE,stdout=sp.PIPE,creationflags=sp.CREATE_NO_WINDOW)
    def send(self,x):
        self.p.stdin.write((json.dumps(x,ensure_ascii=False)+'\n').encode());self.p.stdin.flush()
    def read(self):
        raw=self.p.stdout.readline()
        assert raw,'server exit '+str(self.p.poll())
        return json.loads(raw)
    def rpc(self,method,**payload):
        global count
        count+=1
        request_id=count
        self.send(dict(jsonrpc="2.0",id=request_id,method=method,params=payload))
        msg=self.read()
        assert msg['id']==request_id,msg
        return msg
    def call(self,name,err=False,**args):
        msg=self.rpc('tools/call',name=name,arguments=args)
        if err:
            assert 'error' in msg or msg['result']['isError'],msg
            return msg
        obj=msg['result']
        assert not obj['isError'],obj
        assert json.loads(obj['content'][0]['text'])==obj['structuredContent']
        return obj['structuredContent']
    def init(self):
        assert self.rpc("initialize",protocolVersion="2025-11-25",capabilities={},clientInfo={"name":"Test","version":"1"})['result']['protocolVersion']=='2025-11-25'
        self.send(dict(jsonrpc="2.0",method="notifications/initialized"))
        return [v['name'] for v in self.rpc("tools/list")['result']['tools']]
    def close(self):
        self.p.stdin.close();assert self.p.wait(timeout=5)==0
if __name__=='__main__':
    c=Mcp()
    assert len(c.init())==8
    assert c.call("get_status")['meetings']==3
    assert c.call("get_status",meeting_id=id3)['items'][0]['percent']==53
    assert c.call("list_meetings",limit=2)['next_offset']==2
    assert c.call("list_meetings",source="Teams",to="2026-12-18")['total']==1
    assert c.call("list_meetings",**{'from':'2026-12-19'})['total']==2
    assert c.call("get_transcript",meeting_id=id1,limit=1)['items'][0]['start_ms']==2350
    assert c.call("get_transcript",meeting_id=id1,offset=2)['items'][0]['text'].endswith('est bonne.')
    assert c.call("get_transcript",meeting_id=id2,speaker='Participants')['total']==1
    assert c.call("search_transcripts",query="BUDGET")['total']==2
    assert c.call("search_transcripts",query="projet approuve")['total']==1
    assert c.call("search_transcripts",query="product launch",mode='phrase')['total']==1
    assert c.call("search_transcripts",query="secret")['total']==0
    assert c.call("search_transcripts",query="budget invoice",mode="any",speaker="Participants")['total']==2
    assert c.call("get_context",meeting_id=id1,position_ms=6500,radius=1)['focus_index']==1
    assert c.call("get_live_transcript",meeting_id=id3)['items'][0]['start_ms']==47000
    c.call("get_transcript",True,meeting_id=id4)
    c.call("get_transcript",True,meeting_id='../foo')
    c.call('list_meetings',True,limit=-1)
    c.call('list_meetings',True,**{'from':'2026-02-31'})
    c.call('list_meetings',True,folder='C:')
    c.call('add_note',True,meeting_id=id1,text='forbidden')
    c.call('open_recording',True,meeting_id=id1)
    c.close()
    print('P0 / lecture, filtres, recherche FTS5, protection OK')
    c=Mcp('--allow-notes','--allow-open')
    assert len(c.init())==10
    note=c.call("add_note",meeting_id=id1,text='Vérifier demain.',position_ms=2380)
    assert c.call("list_notes",meeting_id=id1)['items'][0]['note_id']==note['note_id']
    c.call('add_note',True,meeting_id=id4,text='no')
    meta={'io.modelcontextprotocol/protocolVersion':'2026-07-28','io.modelcontextprotocol/clientInfo':{'name':'Demo','version':'1.0'},'io.modelcontextprotocol/clientCapabilities':{}}
    assert c.rpc("server/discover",_meta=meta)['result']['resultType']=='complete'
    assert c.rpc('tools/list',_meta=meta)['result']['resultType']=='complete'
    assert c.rpc('ping',_meta={'io.modelcontextprotocol/protocolVersion':'2999-11-11'})['error']['code']==-32022
    c.close()
    print('Contexte, brouillon, permissions, notes et découverte OK',count)
