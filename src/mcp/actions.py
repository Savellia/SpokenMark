from tests import *
# File lock owned by this test only. The server sees a live capture without an open microphone.
k=ctypes.WinDLL('kernel32',use_last_error=True)
openFile=k.CreateFileW
openFile.argtypes=[ctypes.c_wchar_p,ctypes.c_ulong,ctypes.c_ulong,ctypes.c_void_p,ctypes.c_ulong,ctypes.c_ulong,ctypes.c_void_p]
openFile.restype=ctypes.c_void_p
lock=a/'capture.lock'
h=openFile(str(lock),0x40000000,1,None,2,128,None)
assert h not in [None,ctypes.c_void_p(-1).value]
c=Mcp('--allow-open')
try:
    c.init()
    assert c.call("get_status")['recording']==1
    assert c.call('get_live_transcript')['items'][0]['start_ms']==47000
    (a/'brouillon.txt').write_text('00:00:49   Moi   Modifié.',encoding='utf-8-sig')
    assert c.call('get_live_transcript')['items'][0]['start_ms']==49000
    c.call("open_recording",True,meeting_id=id3)
    print("Capture lock and draft refresh OK")
finally:
    k.CloseHandle(ctypes.c_void_p(h));lock.unlink()
marker=bin/'player-ready.txt'
if marker.exists():marker.unlink()
r=c.call('open_recording',meeting_id=id1,position_ms=6230)
assert r['opened'] and not r['autoplay']
for n in range(60):
    if marker.is_file() and marker.read_text()=='6230':break
    time.sleep(.1)
assert marker.read_text()=='6230'
print('Player via MCP 6230ms OK')
c.send(dict(jsonrpc="2.0",id="pending",method="tools/call",params={"name":"search_semantic","arguments":{"query":"test"}}))
time.sleep(.12)
c.send(dict(jsonrpc="2.0",method="notifications/cancelled",params={"requestId":"pending"}))
assert c.call("list_meetings")['total']==3
print('Cancellation OK')
c.close()
