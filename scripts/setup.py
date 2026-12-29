"""Build the small Windows installer only from a reviewed standard release."""
import argparse, hashlib, json, os, re, subprocess, sys, zipfile
from pathlib import Path
from urllib.parse import urlsplit
sys.dont_write_bytecode=True
from privacy import source_files, LIST

repo=Path(__file__).resolve().parents[1]
def require(ok, message):
    if not ok: raise SystemExit(message)

def sha(path):
    with path.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()

def regular(path):
    require(path.is_file() and not path.is_symlink() and
            not any(getattr(p.lstat(),'st_file_attributes',0)&1024 for p in (path,*path.parents)),
            'Missing or redirected file: '+path.name)

def package(build, cache, dest, signed_dir=None):
    sources=source_files(repo)
    require((build/'release.sha256').read_text('ascii').strip()==sha(repo/LIST),'Rebuild with --release')
    files=json.loads((build/'inventory.json').read_text('utf8'))
    require(sorted(files)==sources['packaging/portable-files.txt'].decode('ascii').splitlines(),'Unexpected files')
    dependencies=json.loads(sources['dependencies.lock.json'])
    output=build/'outputs'
    signed={}
    if signed_dir is not None:
        from signing import verified
        signed=verified('application',output,signed_dir)
    # Never embed a live installation or an unlisted file. Large inputs and third-party
    # tools are obtained from the upstream locations pinned in the source checkout.
    downloads=['flac.zip','flac-1.5.0.tar.xz','whisper.zip','node.exe','cloudflared.exe',
               'vad.bin','model_quantized.onnx','ggml-large-v3-turbo.bin']
    entries=[]
    for name in downloads:
        spec=dependencies[name]
        regular(cache/name)
        url=urlsplit(spec['url'])
        require(url.scheme=='https' and url.hostname and not url.username and not url.password and
                not url.query and not url.fragment and sha(cache/name)==spec['sha256'],'Check '+name)
        entries.append(dict(name=name,url=spec['url'],hash=spec['sha256'],size=(cache/name).stat().st_size))
    records=[]
    local={}
    for path in sorted(files):
        require(re.fullmatch(r'[\w./-]+',path) and '..' not in path and not path.startswith('/'),'Unexpected path')
        p=output/path
        regular(p)
        require(sha(p)==files[path],'Payload changed: '+path)
        name=p.name
        source=member=''
        if name in downloads:
            source=name
            require(files[path]==dependencies[name]['sha256'],'Incorrect pin')
        elif path.startswith('Whisper/Flac/'):
            source='flac.zip'
            member='flac-1.5.0-win/'+('Win64/' if name in ('flac.exe','libFLAC.dll') else '')+name
        elif path.startswith('Whisper/'):
            source='whisper.zip'
            member='Release/'+name
        else:
            limit=5_000_000 if path=='MCP/vocab.bin' else 4_000_000
            require(p.stat().st_size<limit,'Unexpected embedded file: '+path)
            local[path]=signed.get(path) if path in signed else p.read_bytes()
            if path in signed:
                files[path]=hashlib.sha256(local[path]).hexdigest()
            require(len(local[path])<limit and hashlib.sha256(local[path]).hexdigest()==files[path],'File changed')
        if member:
            with zipfile.ZipFile(cache/source) as archive:
                require(hashlib.sha256(archive.read(member)).hexdigest()==files[path],'Archive mismatch: '+member)
        records.append(dict(path=path,source=source,member=member,hash=files[path],
                            size=len(local[path]) if path in local else p.stat().st_size))
    require(signed.keys()<=local.keys(),'Signed component missing from installer')
    require({r['source'] for r in records}==set(downloads)|{''},'Unused download')
    require(sum(map(len,local.values()))<12_000_000,'Unexpected embedded payload')
    payload=build/'setup.zip'
    with zipfile.ZipFile(payload,'x') as z:
        def add(name,data):
            z.writestr(zipfile.ZipInfo(name),data,compress_type=zipfile.ZIP_DEFLATED)
        add('manifest.json',json.dumps(dict(files=records,downloads=entries),sort_keys=True))
        for path,data in sorted(local.items()):add(path,data)
    vswhere=Path(os.environ['ProgramFiles(x86)'])/'Microsoft Visual Studio/Installer/vswhere.exe'
    vs=subprocess.check_output([vswhere,'-latest','-products','*','-requires','Microsoft.Component.MSBuild',
                                '-property','installationPath'],text=True).strip()
    compiler=Path(vs)/'MSBuild/Current/Bin/Roslyn/csc.exe'
    dest.mkdir(exist_ok=True,parents=True)
    exe=dest/'SpokenMark-Setup-x64.exe'
    checksum=exe.with_name(exe.name+'.sha256')
    require(not exe.exists() and not checksum.exists(),'Choose a new destination')
    require(source_files(repo)==sources,'Sources changed')
    subprocess.run([compiler,'/nologo','/target:winexe','/platform:x64','/define:SETUP','/codepage:65001',
                    '/deterministic+','/optimize+',f'/pathmap:{repo}=.',f'/out:{exe}',
                    '/win32icon:src/SpokenMark.ico','/resource:src/SpokenMark.ico,SpokenMark.ico',
                    f'/resource:{payload},setup.zip','/r:System.IO.Compression.dll',
                    '/r:System.Web.Extensions.dll','/r:Microsoft.CSharp.dll',
                    'src/Version.cs','src/UserData.cs','src/Ui.cs','src/Install.cs','src/Setup.cs'],
                   cwd=repo,check=True)
    require(source_files(repo)==sources,'Sources changed')
    checksum.write_text(sha(exe)+'  '+exe.name+'\n',encoding='ascii',newline='\n')
    print(exe.name,exe.stat().st_size,'bytes,',len(local),'embedded files,',sum(e['size'] for e in entries),'download bytes')

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--build-dir',type=Path,default=repo/'build')
    parser.add_argument('--cache',type=Path,default=repo/'.cache')
    parser.add_argument('--destination',type=Path,default=repo/'dist')
    parser.add_argument('--signed-dir',type=Path,help='Exact set of SignPath-signed SpokenMark application files')
    args=parser.parse_args()
    package(args.build_dir.resolve(),args.cache.resolve(),args.destination.resolve(),args.signed_dir)
