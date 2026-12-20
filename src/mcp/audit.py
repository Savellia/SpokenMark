"""Regression cases for the test build only, kept separate from SpokenMark's archive."""
from tests import *
import math,uuid
checks=0
fail=[]
def verify(test,condition):
    global checks
    checks+=1
    print("PASS" if condition else "FAIL",test,flush=True)
    if not condition:fail.append(test)
def tool(name,**args):
    r=c.rpc('tools/call',name=name,arguments=args)
    if 'error' in r or r['result'].get('isError'):return None
    return r['result']['structuredContent']
c=Mcp('--allow-notes')
try:
    names=c.init()
    verify('note-only permission','add_note' in names and 'open_recording' not in names)
    verify('forced player rejected',tool('open_recording',meeting_id=id1)==None)
    verify('offset at end',tool('get_transcript',meeting_id=id1,offset=4)['next_offset'] is None)
    verify('time filter',[s['index'] for s in tool('get_transcript',meeting_id=id1,start_ms=6000,end_ms=9900)['items']]==[1])
    verify('invalid interval',tool('get_transcript',meeting_id=id1,start_ms=8000,end_ms=200)==None)
    verify('inconsistent context rejected',tool('get_context',meeting_id=id1,index=1,position_ms=1)==None)
    verify('stable paging',sum((tool('get_transcript',meeting_id=id1,offset=i,limit=1)['items'] for i in range(4)),[])==tool('get_transcript',meeting_id=id1)['items'])
    verify('ISO dates inclusive',tool('list_meetings',**{'from':'2026-12-19','to':'2026-12-19'})['total']==1)
    verify('flags paused before text',tool('get_live_transcript',meeting_id=id1)==None)
    # Set and clear a marker on a fixture with searchable content and new notes.
    note=tool('add_note',meeting_id=id1,text='Vérifier 🚀\nRéunion',position_ms=5200)
    verify('note unicode',note and note['text']=='Vérifier 🚀\nRéunion')
    verify('semantic warm-up',tool('search_semantic',query='holidays',meeting_id=id1)['total']==4)
    marker=d/'.mcp-ignore'
    assert not marker.exists()
    marker.touch()
    try:
        verify('hidden status',tool('get_status',meeting_id=id1)['meetings']==0)
        verify('hidden keyword',tool('search_transcripts',query='vacances')['total']==0)
        verify('hidden semantic after caching',tool('search_semantic',query='vacances',meeting_id=id1)['total']==0)
        for t,opts in [('get_transcript',{}),('get_context',{'index':0}),('list_notes',{}),('add_note',{'text':'interdit'})]:
            verify('hidden '+t,tool(t,meeting_id=id1,**opts) is None)
    finally:marker.unlink()
    verify('available again',tool('search_transcripts',query='vacances')['total']==1)
    # A previous draft cannot become the current one on retry.
    draft=a/'brouillon.txt'
    attempt=a/'attempt'
    assert not attempt.exists()
    attempt.write_text(uuid.uuid4().hex)
    os.utime(draft,(time.time()-30,time.time()-30))
    try:
        snap=tool('get_live_transcript',meeting_id=id3)
        verify('stale draft withheld',snap and snap['waiting_for_draft'] and not snap['items'])
        draft.write_text('00:00:02   Moi   Deuxième traitement.',encoding='utf-8')
        snap=tool('get_live_transcript',meeting_id=id3)
        verify('new draft available',snap and not snap['waiting_for_draft'] and snap['items'][0]['start_ms']==2000)
        draft.write_text("En attente des premières paroles…",encoding='utf-8')
        snap=tool('get_live_transcript',meeting_id=id3)
        verify('placeholder still waiting',snap and snap['waiting_for_draft'] and not snap['items'])
    finally:attempt.unlink()
    bad=m/'transcript.srt'
    assert not bad.exists()
    try:
        bad.write_text('1\n00:93:00,000 --> 00:93:01,000\nMoi   corrupt\n',encoding='utf-8')
        r=tool('search_transcripts',query='budget')
        verify('bad SRT, fallback text in global search',r and r['total']==2)
        r=tool('get_transcript',meeting_id=id2)
        verify('bad SRT, fallback text directly',r and r['total']==2)
        bad.write_text('1\n00:00:11,000 --> 00:00:12,000\nMoi   partial\n\n2\n00:95:02,002 --> 00:95:04,002\nParticipants   invalid\n',encoding='utf-8')
        r=tool('get_transcript',meeting_id=id2)
        verify('mixed invalid subtitles use whole TXT',r and r['total']==2)
        txt=m/'transcript.txt'
        original=txt.read_bytes()
        try:
            txt.unlink()
            r=tool('search_transcripts',query='budget')
            verify('unreadable archive isolated and reported',r and r['total']==1 and r['skipped_meetings']==1)
            verify('direct read of bad archive fails clearly',tool('get_transcript',meeting_id=id2)==None)
        finally:txt.write_bytes(original)
    finally:bad.unlink(missing_ok=True)
    p=m/('mcp-note-'+uuid.uuid4().hex+'.json')
    try:
        tool('add_note',meeting_id=id2,text='note intacte')
        p.write_text(json.dumps({'position_ms':'??','text':'invalid'}))
        r=tool('list_notes',meeting_id=id2)
        verify('invalid note isolated',r and all(n['text']!='invalid' for n in r['items']) and any(n['text']=='note intacte' for n in r['items']))
    finally:p.unlink(missing_ok=True)
    p=m/'etat.txt'
    assert not p.exists()
    try:
        p.write_text('x'*40000)
        r=tool("list_meetings")
        verify('bad status isolated',r and r['total']==3)
    finally:p.unlink(missing_ok=True)
    c.p.stdin.write(b'{bad\n');c.p.stdin.flush()
    verify('parse error handled',c.read()['error']['code']==-32700)
    verify('still responds after error',c.rpc('ping')['result']=={})
finally:c.close()
print('checks',checks,'failed',len(fail))
if fail:sys.exit(1)
