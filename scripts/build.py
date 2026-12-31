"""Build from a clean, ignored work tree. No audio, user profile or installed app is read."""
import argparse,hashlib,json,os,shutil,subprocess,sys,zipfile
from pathlib import Path
from urllib.request import urlopen
sys.dont_write_bytecode=True
from privacy import source_files, Rejected

repo=Path(__file__).resolve().parents[1]
dependencies=json.loads((repo/'dependencies.lock.json').read_text('utf8'))
model='ggml-large-v3-turbo.bin'
def require(ok,message):
    if not ok: raise RuntimeError(message)
def digest(f):
    with open(f,'rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
def get(name):
    item=dependencies[name]
    f=cache/name
    if not f.exists():
        require(not args.offline,'Not cached: '+name)
        temp=f.with_suffix(f.suffix+'.partial')
        for attempt in range(3):
            try:
                print('Fetching',name,flush=True)
                with urlopen(item['url'],timeout=150) as r,open(temp,'wb') as out:
                    require(r.url.startswith('https://'),'HTTPS required')
                    shutil.copyfileobj(r,out,1024*1024)
                require(digest(temp)==item['sha256'],'Unexpected download: '+name)
                temp.replace(f)
                break
            except Exception:
                if attempt==2:raise
    require(digest(f)==item['sha256'],'Invalid dependency: '+name)
    return f
def copy(file,directory):
    directory.mkdir(exist_ok=True,parents=True)
    shutil.copyfile(file,directory/file.name)
def run(*a,here=None):
    subprocess.run([str(x) for x in a],cwd=here or root,check=True)
def ps(name,*params):run('pwsh.exe','-NoProfile','-NonInteractive','-File',name,*params)
def unzip(name,where):
    with zipfile.ZipFile(get(name)) as z:z.extractall(where)
def check_native_paths(payload, directory):
    lower=payload.lower()
    for path in (str(directory.resolve()),str(Path.home()),os.sep+'Users'+os.sep):
        for variant in (path,path.replace('\\','/'),path.replace('/','\\')):
            for encoding in ('utf8','utf-16le'):
                require(variant.encode(encoding).lower() not in lower,'Private path in native helper')

def release_profile(sources, files, accelerated):
    expected=sources['packaging/portable-files.txt'].decode('ascii').splitlines()
    if accelerated:
        expected+=sources['packaging/store-accelerator.txt'].decode('ascii').splitlines()
    require(sorted(files)==sorted(expected),'Unexpected release payload')
    return 'store-accelerated.sha256' if accelerated else 'release.sha256'

def acceleration(sources):
    require(sys.version_info[:2]==(3,12),'Use x64 CPython 3.12')
    unzip('whisper-src.zip',work/'src')
    src=work/'src/whisper.cpp-b5907'
    # Also work when the default build directory lives inside our own Git checkout.
    subprocess.run(['git','apply','--whitespace=nowarn',work/'spokenmark-engine.patch'],
                   cwd=src,check=True,env={**os.environ,'GIT_CEILING_DIRECTORIES':str(src.parent)})
    run(sys.executable,'-m','pip','--disable-pip-version-check','install','--only-binary=:all:','--no-deps','--require-hashes','--no-compile','--target',work/'accel','--find-links',cache,
        *(['--no-index'] if args.offline else []),'-r',repo/'scripts/accelerator.txt')
    # Only the staged diagnostic labels change. MSVC expands __FILE__ to
    # absolute paths for both the application and third-party headers.
    for header,label,count in [(src/'ggml/include/ggml.h','ggml',1),
                               (src/'src/whisper.cpp','whisper.cpp',1),
                               (work/'accel/openvino/include/openvino/core/except.hpp','OpenVINO',4)]:
        data=header.read_bytes()
        require(data.count(b'__FILE__')==count,'Review native diagnostics before building')
        header.write_bytes(data.replace(b'__FILE__',b'"'+label.encode('ascii')+b'"'))
    ps('work/native.ps1')
    check_native_paths((output/'Whisper/Fast/spokenmark-engine.exe').read_bytes(),work)
    os.environ['PYTHONPATH']=str(work/'accel')
    os.environ['OPENVINO_TELEMETRY_OPTOUT']='1'
    run(sys.executable,work/'encode.py')
    for name in sources:
        if name.startswith('licenses/') and 'third-party' in name:
            copy(repo/name,output/'Whisper/Fast/OpenVINO-licenses')
    copy(repo/'licenses/OpenVINO.txt',output/'Whisper/Fast/OpenVINO-licenses')
def build():
    os.environ['PYTHONUTF8']='1'
    os.environ['PYTHONDONTWRITEBYTECODE']='1'
    require(not work.exists() and not output.exists(),'Use a new empty --build-dir for each build.')
    cache.mkdir(parents=True,exist_ok=True)
    # Snapshot explicitly reviewed inputs only. Ignored files and links must never be copied.
    try:
        sources=source_files(repo,strict=args.release)
    except Rejected as exc:
        raise SystemExit('Source review failed: '+str(exc)) from None
    work.mkdir(parents=True)
    for name,payload in sources.items():
        if name.startswith('src/'):
            target=work/name[4:]
            target.parent.mkdir(parents=True,exist_ok=True)
            target.write_bytes(payload)
    def include(name,directory):
        directory.mkdir(parents=True,exist_ok=True)
        (directory/Path(name).name).write_bytes(sources[name])
    output.mkdir()
    (work/'audit').mkdir()
    for part in ('core','wasapi'):unzip(part+'.zip',work/part)
    copy(get('onnxruntime_c_api.h'),work/'mcp')
    for n in ('tokenizer.json','model_quantized.onnx'):copy(get(n),work/'mcp/minilm')
    run(sys.executable,work/'mcp/vocab.py')
    ps('work/build.ps1')
    ps('work/install.ps1')
    ps('work/mcp/build.ps1','-Vectors')
    for name in sources:
        if name.startswith('src/remote/stage/'):
            include(name,output/'MCP/Remote')
    for name in ('node.exe','cloudflared.exe'):copy(get(name),output/'MCP/Remote')
    whisper=output/'Whisper'
    unzip('flac.zip',work/'flac')
    flac=work/'flac/flac-1.5.0-win'
    for name in ('flac.exe','libFLAC.dll'):copy(flac/'Win64'/name,whisper/'Flac')
    for f in flac.glob('COPYING*'):copy(f,whisper/'Flac')
    copy(get('flac-1.5.0.tar.xz'),whisper/'Flac')
    copy(repo/'artwork/mark-150.png',output/'artwork')
    copy(repo/'LICENSE',output)
    # The installed copy links to the notices in the portable distribution.
    notices=(repo/'THIRD_PARTY.md').read_text('utf8')
    for src,dst in [('src/License.txt','licenses/NAudio/License.txt'),('src/mcp/minilm/','MCP/'),
                    ('src/mcp/','MCP/'),('src/remote/stage/','MCP/Remote/')]:
        notices=notices.replace(src,dst)
    (output/'THIRD_PARTY.md').write_text(notices,encoding='utf8')
    copy(repo/'dependencies.lock.json',output)
    copy(repo/'scripts/accelerator.txt',output/'scripts')
    copy(repo/'src/spokenmark-engine.patch',output/'src')
    for name in sources:
        if name.startswith('licenses/'):
            include(name,output/'licenses')
    copy(work/'License.txt',output/'licenses/NAudio')
    copy(repo/'docs/Mode-emploi.md',output/'docs')
    copy(repo/'docs/MCP.md',output/'docs')
    for name in ('README.md','SECURITY.md','CONTRIBUTING.md','docs/relay-fr.md','docs/hosting.md','docs/updates.md'):
        if (repo/name).exists():copy(repo/name,output/Path(name).parent)
    for name in sources:
        if name.startswith('docs/images/'):
            include(name,output/'docs/images')
    if not args.test_only:
        unzip('whisper.zip',work/'whisper')
        for f in (work/'whisper/Release').glob('*'):
            if (f.suffix=='.dll' and f.name!='parakeet.dll') or f.name=='whisper-cli.exe':copy(f,whisper)
        for name in (model,'vad.bin'):copy(get(name),whisper)
        if args.accelerated:acceleration(sources)
    if args.tests:
        ps('work/mcp/build.ps1','-Tests')
        test=work/'mcp/testbin'
        shutil.copytree(output/'MCP',test/'MCP')
        copy(whisper/'Flac/libFLAC.dll',test/'Whisper/Flac')
        for name in ('test-entry.cjs','setup-tests.cjs','online-proof.cjs'):copy(work/'remote'/name,test/'MCP/Remote')
        run(sys.executable,work/'mcp/tests.py')
    inventory = {p.relative_to(output).as_posix():digest(p)
                 for p in sorted(output.rglob('*')) if p.is_file()}
    if args.release:
        marker=release_profile(sources,inventory,args.accelerated)
        require(source_files(repo)==sources,'Source changed during build')
        (root/marker).write_text(digest(repo/'scripts/public-files.txt'),encoding='ascii')
    (root/'inventory.json').write_text(json.dumps(inventory,indent=2),encoding='utf8')
    print('Build complete:',output)
if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--cache',type=Path,default=repo/'.cache')
    parser.add_argument('--build-dir',type=Path,default=repo/'build')
    parser.add_argument('--release',action='store_true',help='Require reviewed sources and a complete standard or Store payload')
    parser.add_argument('--offline',action='store_true')
    parser.add_argument('--tests',action='store_true')
    parser.add_argument('--test-only',action='store_true',help='Omit the speech engine and large weights')
    parser.add_argument('--accelerated',action='store_true')
    args=parser.parse_args()
    require(not(args.accelerated and args.test_only),'Select either --accelerated or --test-only')
    require(not(args.release and args.test_only),'Release packages require the full build')
    root=args.build_dir.resolve();cache=args.cache.resolve()
    work=root/'work';output=root/'outputs'
    build()
