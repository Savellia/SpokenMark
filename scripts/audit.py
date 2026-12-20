"""Check the exact source inventory. Never print captured data or a matching value."""
import argparse, re, subprocess, sys, io
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]
RULES = [
    rb"(?i)(?:[A-Z]:[\\/]+Users[\\/]+|/(?:Users|home)/)[\w.-]+[\\/]",
    rb"(?i)https?://(?:spokenmark|echolocal)-[a-f0-9]{16}\.[a-z0-9-]+\.workers\.dev",
    rb"-----BEGIN (?:[A-Z]+ )?PRIVATE KEY-----",
    rb"(?i)\b(?:gh[pousr]_|github_pat_|sk-proj-|AKIA|xox[bp]-)[a-z0-9_-]{16,}",
    rb'(?i)(?:client_secret|access_token|refresh_token|password|api_key)["\x27]?\s*[:=]\s*["\x27][a-z0-9._+/=-]{24,}',
    rb"(?i)\b(?:teams|meet)_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}\b",
]
FIXTURES = {
    b'Meet_2026-12-19_10-20-30-333',
    b'Meet_2026-12-22_08-15-00-000',
    b'Teams_2026-12-18_09-10-11-222',
    b'Teams_2026-12-19_09-09-10-011',
}
ALLOW = re.compile(r"(?:LICENSE|\.git(?:ignore|attributes)|[A-Z_]+\.md|dependencies\.lock\.json|"
    r"\.github/(?:workflows/[\w-]+\.yml|ISSUE_TEMPLATE/[\w-]+\.(?:md|yml)|pull_request_template\.md)|"
    r"artwork/(?:mark-(?:44|50|150|256|512)\.png|spokenmark\.svg)|docs/(?:[\w-]+\.md|images/[\w-]+\.png)|"
    r"licenses/(?:[\w.-]+\.txt|FLAC-COPYING\.(?:GPL|Xiph|LGPL|FDL))|packaging/AppxManifest\.xml|"
    r"(?:src|scripts|tests)/(?:mcp/|mcp/minilm/|remote/|remote/stage/)?"
    r"(?:[\w-]+\.(?:py|cs|ps1|cpp|cmd|cjs|mjs|patch)|(?:LICENSE-[\w-]+|License|accelerator)\.txt|setup-lock\.json|SpokenMark\.ico))")
def git(*args):
    return subprocess.check_output(['git', *args], cwd=ROOT)
def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--staged', action='store_true', help='Check staged blobs instead of working files')
    args = parser.parse_args()
    files = git('ls-files', '-z', '--cached').decode().strip('\0').split('\0')
    issues = 0
    staged = {}
    if args.staged:
        # Use the index, including file modes, without running a process per file.
        rows = git('ls-files', '-s', '-z').decode().rstrip('\0').split('\0')
        entries = [row.split('\t',1) for row in rows]
        if any(not entry.startswith(('100644 ', '100755 ')) for entry,_ in entries):
            print('Source tree may contain only regular files')
            return 1
        ids = ''.join(entry.split()[1]+'\n' for entry,_ in entries)
        blobs = io.BytesIO(subprocess.check_output(['git','cat-file','--batch'],cwd=ROOT,input=ids.encode()))
        for _, name in entries:
            size = int(blobs.readline().split()[-1])
            staged[name] = blobs.read(size)
            if blobs.read(1) != b'\n': raise ValueError('Invalid Git object')
    for name in files:
        p = ROOT / name
        if not ALLOW.fullmatch(name) or p.is_symlink() or not p.resolve().is_relative_to(ROOT):
            print('Unexpected path or link in source inventory')
            issues += 1
            continue
        data = staged[name] if args.staged else p.read_bytes()
        if len(data)>4_000_000 or (b'\0' in data and p.suffix not in ('.png','.ico')):
            print('Unexpected size or binary:', name)
            issues += 1
        for i, pattern in enumerate(RULES):
            if i==5 and (name=='scripts/audit.py' or 'test' in name.lower() or name.startswith(('src/mcp/','src/remote/'))):
                # Allow only the specific identifiers used by reproducible fixtures.
                matches = re.findall(pattern, data)
                if all(value in FIXTURES for value in matches):
                    continue
            if re.search(pattern,data) or re.search(pattern,data.replace(b'\0',b'')):
                print('Review rule',i+1,'in',name)
                issues += 1
    print(len(files),'tracked files,', issues, 'issues')
    return int(issues != 0)
if __name__ == '__main__':
    sys.exit(main())
