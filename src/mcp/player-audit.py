from tests import *
c=Mcp('--allow-open')
try:
    assert 'add_note' not in c.init()
    res=c.rpc('tools/call',name='open_recording',arguments=dict(meeting_id=id1,position_ms=60000))
    print("60s seek in 20s recording. Rejected:",res.get('result',{}).get('isError',False))
    assert res.get('result',{}).get('isError',False)
    r=c.call('open_recording',meeting_id=id1,position_ms=6230)
    assert r['opened'] and not r['autoplay'] and r['position_ms']==6230
    print("Valid seek acknowledged")
    file=m/'mix.flac'
    assert not file.exists()
    flac=wd.parents[1]/'outputs'/'Whisper'/'Flac'/'flac.exe'
    sp.run([str(flac),'-s','-o',str(file),str(d/'mix.wav')],check=True,creationflags=sp.CREATE_NO_WINDOW)
    try:
        marker=bin/'player-ready.txt'
        if marker.exists():marker.unlink()
        r=c.call('open_recording',meeting_id=id2,position_ms=9470)
        for n in range(60):
            if marker.exists() and marker.read_text():break
            time.sleep(.1)
        print('FLAC displayed position',marker.read_text())
        assert abs(int(marker.read_text())-9470)<=1
        time.sleep(.3)
    finally:file.unlink()
    (m/'mix.wav').write_bytes(b'Not a WAV')
    try:
        res=c.rpc('tools/call',name='open_recording',arguments=dict(meeting_id=id2,position_ms=0))
        assert res['result']['isError']
        print('Invalid audio rejected')
    finally:(m/'mix.wav').unlink()
finally:c.close()
