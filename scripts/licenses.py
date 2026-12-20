"""Verify the bundled notices and describe locked inputs. Does not grant legal clearance."""
from pathlib import Path
import argparse, hashlib, json, re

root=Path(__file__).resolve().parents[1]
def check(ok,label):
    if not ok: raise SystemExit('Component review failed: '+label)

def digest(path):
    with path.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()

def run(build):
    out=build/'outputs'
    files=json.loads((build/'inventory.json').read_text('utf8'))
    lock=json.loads((root/'dependencies.lock.json').read_text('utf8'))
    full='Whisper/ggml-large-v3-turbo.bin' in files
    required=set((root/'packaging/portable-files.txt').read_text('ascii').splitlines())
    if not full:
        required={p for p in required if not p.startswith('Whisper/') or p.startswith('Whisper/Flac/')}
    check(set(files)==required,'review the exact distribution, including any optional engines')
    for p,h in files.items():
        check(digest(out/p)==h,'changed file '+p)
    check('Whisper/parakeet.dll' not in files,'extra engine')
    notices=(out/'THIRD_PARTY.md').read_text('utf8')
    links=re.findall(r'\]\(([^)]+)\)',notices)
    for link in links:
        if not link.startswith('https://'): check(link in files,'missing notice '+link)
    for n in ('FDL','GPL','LGPL','Xiph'):
        check(files['Whisper/Flac/COPYING.'+n]==files['licenses/FLAC-COPYING.'+n],'FLAC '+n)
    for n,p in [('flac-1.5.0.tar.xz','Whisper/Flac/'),('node.exe','MCP/Remote/'),('cloudflared.exe','MCP/Remote/'),
                ('model_quantized.onnx','MCP/'),('ggml-large-v3-turbo.bin','Whisper/'),('vad.bin','Whisper/')]:
        if full or p!='Whisper/':check(lock[n]['sha256']==files[p+n],n)
    packages=json.loads((out/'MCP/Remote/setup-lock.json').read_text('utf8'))['packages']
    npm=[]
    for name,p in packages.items():
        if not name:continue
        check(p.get('integrity','').startswith('sha512-') and p.get('resolved','').startswith('https://registry.npmjs.org/'),'npm integrity '+name)
        npm.append(dict(name=name,version=p['version'],license=p.get('license','REVIEW'),bundled=False))
    raw=(out/'MCP/Remote/cloudflared.exe').read_bytes()
    modules=sorted(set((a.decode(),b.decode()) for a,b in re.findall(rb'\ndep\t([A-Za-z0-9._~+/-]+)\t([v0-9a-zA-Z.+_-]+)(?=[\t\n])',raw)))
    check(len(modules)>10,'inspect cloudflared module metadata')
    report=dict(lockedInputs=lock,files=files,optionalNpm=npm,cloudflaredModules=modules,
                remainingReview=['Go module notices and vendored components','FLAC linked libraries and source correspondence',
                                 'Tokenizer and converted weights','MSVC redistribution','Optional accelerator excluded'])
    (build/'component-review.json').write_text(json.dumps(report,indent=2,sort_keys=True)+'\n',encoding='utf8')
    print('Inventory and notices OK:',len(files),'files,',len(npm),'optional npm packages,',len(modules),'Go module records. Human review still required.')

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--build-dir',type=Path,required=True)
    run(parser.parse_args().build_dir)
