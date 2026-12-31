"""Verify the bundled notices and describe locked inputs. Does not grant legal clearance."""
from pathlib import Path
import argparse, hashlib, json, re, struct, tarfile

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
    accelerated=(build/'store-accelerated.sha256').is_file()
    if accelerated:
        check(full and not (build/'release.sha256').exists(),'conflicting build profiles')
        required.update((root/'packaging/store-accelerator.txt').read_text('ascii').splitlines())
        for notice in ('OpenVINO.txt','runtime-third-party-programs.txt','onetbb_third-party-programs.txt','onednn_third-party-programs.txt'):
            check(files['Whisper/Fast/OpenVINO-licenses/'+notice]==files['licenses/'+notice],notice)
            upstream='LICENSE' if notice=='OpenVINO.txt' else notice
            matches=list((build/'work/accel').glob('openvino-*.dist-info/**/'+upstream))
            check(len(matches)==1 and files['licenses/'+notice]==digest(matches[0]),'wheel notice '+notice)
        for name in ('openvino','openvino_intel_gpu_plugin','openvino_intel_cpu_plugin','openvino_ir_frontend','tbb12','tbbbind_2_5','tbbmalloc'):
            dll=name+'.dll'
            check(files['Whisper/Fast/'+dll]==digest(build/'work/accel/openvino/libs'/dll),'OpenVINO runtime '+name)
        check(files['Whisper/Fast/LICENSE-whisper.txt']==digest(build/'work/src/whisper.cpp-b5907/LICENSE'),'whisper.cpp license')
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
    with tarfile.open(out/'Whisper/Flac/flac-1.5.0.tar.xz','r:xz') as source:
        for name in ('COPYING.GPL','COPYING.FDL','COPYING.LGPL','COPYING.Xiph'):
            original=source.extractfile('flac-1.5.0/'+name).read()
            notice=(out/'Whisper/Flac'/name).read_bytes()
            check(original.replace(b'\r\n',b'\n')==notice.replace(b'\r\n',b'\n'),'source notice '+name)
    for name in ('flac.exe','libFLAC.dll'):
        check(files['Whisper/Flac/'+name]==digest(build/'work/flac/flac-1.5.0-win/Win64'/name),'upstream FLAC '+name)
    tokenizer=build/'work/mcp/minilm/tokenizer.json'
    check(digest(tokenizer)==lock['tokenizer.json']['sha256'],'tokenizer source')
    vocab=json.loads(tokenizer.read_bytes())['model']['vocab']
    with (out/'MCP/vocab.bin').open('rb') as binary:
        check(binary.read(4)==struct.pack('<i',len(vocab)),'vocab size')
        for piece,score in vocab:
            raw=piece.encode('utf8')
            check(binary.read(8+len(raw))==struct.pack('<if',len(raw),score)+raw,'vocab entry')
        check(not binary.read(1),'vocab trailing bytes')
    check(not any(re.match(r'^(?:msvcp|vcruntime|concrt|vcomp)\d+.*\.dll$',Path(p).name,re.I) for p in files),
          'unexpected app-local VC runtime')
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
                verified=dict(flacSourceNotices=4,flacWin64Files=2,vocabularyEntries=len(vocab),
                              openvinoNotices=4 if accelerated else 0,appLocalVcRuntime=False),
                remainingReview=['Go module notices and vendored components','FLAC static dependencies and source completeness',
                                 'Redistribution terms for converted weights and build toolchain'])
    (build/'component-review.json').write_text(json.dumps(report,indent=2,sort_keys=True)+'\n',encoding='utf8')
    print('Inventory and notices OK:',len(files),'files,',len(npm),'optional npm packages,',len(modules),'Go module records. Human review still required.')

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--build-dir',type=Path,required=True)
    run(parser.parse_args().build_dir)
