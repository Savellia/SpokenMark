"""Offline checks for a build made with --tests. Uses TEST binaries exclusively."""
from pathlib import Path
import argparse, os, subprocess, sys
p=argparse.ArgumentParser()
p.add_argument('--build-dir',type=Path,default=Path(__file__).resolve().parents[1]/'build')
p.add_argument('--semantic',action='store_true',help='Requires the system ONNX runtime')
p.add_argument('--fixed',action='store_true',help='Requires Miniflare and Wrangler on NODE_PATH')
args=p.parse_args()
root=args.build_dir.resolve()
os.environ.update(PYTHONDONTWRITEBYTECODE='1',PYTHONUTF8='1',WRANGLER_SEND_METRICS='false',
                  WRANGLER_LOG_PATH=str(root/'work/wrangler.log'))
def run(*a):
    subprocess.run(a,cwd=root,check=True)
if not (root/'work/mcp/testbin/SpokenMark-MCP.exe').is_file():
    raise SystemExit('Run scripts/build.py --tests first')
node=root/'outputs/MCP/Remote/node.exe'
run(sys.executable,'work/mcp/tests.py')
for name in ['selfhost-tests','continuous-tests']:
    run(node,'work/remote/'+name+'.cjs')
run(node,'work/remote/tests.cjs',*(() if args.semantic else ('--without-semantic',)))
if args.semantic:
    run(sys.executable,'work/mcp/index-tests.py')
if args.fixed:
    run(node,'work/remote/fixed-tests.cjs')
