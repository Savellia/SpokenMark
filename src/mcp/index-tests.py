"""Only dummy data under testbin. Never open production archives."""
from tests import *
import hashlib, base64, re, struct, uuid
from concurrent.futures import ThreadPoolExecutor

idx=bin/'SemanticIndex'
assert bin.name=='testbin' and not idx.is_symlink() and not idx.is_junction()
def filename(key):
    return idx/(hashlib.sha256(('EchoLocal/semantic/'+key).encode()).hexdigest()+'.elv')
def search(query='Qui va envoyer la facture ? 314159',**args):
    c=Mcp()
    try:
        c.init()
        r=c.call('search_semantic',query=query,**args)
        print('semantic',r['total'],r['index_stats'],flush=True)
        return r
    finally:
        c.close()
def check(r,total,reused,encoded,write,rebuilt=0,duplicates=0):
    assert r['total']==total
    assert r['index_stats']==dict(reused=reused,encoded=encoded,written=write,rebuilt=rebuilt,duplicates=duplicates,errors=0)
def snapshot():
    return {f.name:(f.stat().st_mtime_ns,f.read_bytes()) for f in idx.glob('*.elv')}
def inspect_fixture(f,meeting,rows):
    # Check format and protection with Windows' own API, independent of C#.
    raw=f.read_bytes()
    signature=''.join(base64.b64encode(hashlib.file_digest((bin/'MCP'/x).open('rb'),'sha256').digest()).decode() for x in ('SpokenMark-Vectors.exe','model_quantized.onnx','vocab.bin'))
    salt=hashlib.sha256(('EchoLocal/MiniLM/1\n'+meeting+'\n'+signature).encode()).digest()
    class Blob(ctypes.Structure):
        _fields_=[('size',ctypes.c_ulong),('data',ctypes.c_void_p)]
    def blob(b):
        return Blob(len(b),ctypes.cast(ctypes.c_char_p(b),ctypes.c_void_p))
    clear=Blob()
    assert ctypes.windll.crypt32.CryptUnprotectData(ctypes.byref(blob(raw)),None,ctypes.byref(blob(salt)),None,None,1,ctypes.byref(clear))
    try:
        data=ctypes.string_at(clear.data,clear.size)
        assert data[:8]==struct.pack('<4sI',b'ELV1',rows) and len(data)==8+rows*(32+384*4)
        for word in (b'314159',b'facture',b'budget',b'invoice',meeting.encode()):
            assert word not in raw and word not in data
        assert data[8:40] not in raw
    finally: ctypes.windll.kernel32.LocalFree(ctypes.c_void_p(clear.data))

first,second=filename(id1),filename(id2)
for f in (first,second): f.unlink(missing_ok=True)
srt=d/'transcript.srt'
old=srt.read_bytes()
txt=m/'transcript.txt'
old2=txt.read_bytes()
ignore=d/'.mcp-ignore'
assert not ignore.exists()
try:
    cold=search()
    check(cold,6,0,6,2)
    assert set(idx.iterdir())=={first,second}
    inspect_fixture(first,id1,4);inspect_fixture(second,id2,2)
    saved=snapshot()
    warm=search()
    check(warm,6,6,0,0)
    assert cold['items']==warm['items'] and saved==snapshot()
    check(search('The launch has been delayed',speaker='Moi',source='Teams'),2,2,0,0)
    assert saved==snapshot()
    print('Restart, exact rankings, DPAPI, speaker and source filters OK',flush=True)
    srt.write_bytes(old.replace(b'invoice',b'estimate').replace(b'19,700',b'19,850'))
    change=search()
    check(change,6,5,1,1)
    assert any(z['segment']['end_ms']==19850 and 'estimate' in z['segment']['text'] for z in change['items'])
    assert snapshot()[second.name]==saved[second.name]
    srt.write_bytes(old)
    first.write_bytes(first.read_bytes()[:18])
    check(search(meeting_id=id1),4,0,4,1,1)
    assert (search()['items']==cold['items'])
    print('Incremental refresh, timestamps, isolated repair OK',flush=True)
    ignore.touch()
    check(search(meeting_id=id1),0,0,0,0)
    assert not first.exists() and second.is_file()
    ignore.unlink()
    check(search(speaker='Moi'),3,1,2,1)
    check(search(),6,4,2,1)
    txt.unlink()
    check(search(source='Meet'),0,0,0,0)
    assert not second.exists() and first.is_file()
    txt.write_bytes(old2)
    print('Manual exclusion, empty result cleanup, partial filter, missing source OK',flush=True)
    first.unlink()
    first.mkdir()
    try:
        r=search(meeting_id=id1)
        assert r['total']==4 and r['index_stats']['errors']>=1 and first.is_dir()
    finally:first.rmdir()
    with ThreadPoolExecutor(max_workers=2) as pool:
        future=[pool.submit(search,meeting_id=id1) for i in range(2)]
        answers=[f.result() for f in future]
        assert all(not x['index_stats']['errors'] for x in answers)
        assert sorted(x['index_stats']['encoded'] for x in answers)==[0,4]
        assert answers[0]['items']==answers[1]['items']
    check(search(meeting_id=id1),4,4,0,0)
    assert not list(idx.glob('*.tmp'))
    print('Unavailable destination, concurrent readers/writers and cleanup OK',flush=True)
finally:
    srt.write_bytes(old);txt.write_bytes(old2)
    ignore.unlink(missing_ok=True)
print('Index tests OK',flush=True)
