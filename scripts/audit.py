"""Verify committed, staged and working sources. Export only a reviewed Git tree."""
import argparse
import hashlib
import io
from pathlib import Path
import subprocess
import sys
import zipfile

from privacy import (LIST, ROOT, LIMIT, Rejected, canonical, digest, parse_list, read_file,
                     require, scan_text, validate_path, verify)

# Initial source tree, reviewed before the per-file release manifest was introduced.
INITIAL = '932e03309795af34bc7ebedc2023fa2bc1e66ebe'

def git(*args, data=b''):
    return subprocess.check_output(['git', '--no-replace-objects', *args], input=data,
                                   cwd=ROOT, stderr=subprocess.DEVNULL)

def git_files(tree=None):
    if tree:
        rows = git('ls-tree','-rlz',tree)
    else:
        rows = git('ls-files','-s','-z')
    entries = {}
    for row in rows.strip(b'\0').split(b'\0'):
        metadata, raw = row.split(b'\t',1)
        fields = metadata.split()
        name = raw.decode('utf8')
        validate_path(name)
        require(fields[0] == b'100644' and name not in entries, 'link, executable or unresolved merge')
        if tree:
            require(fields[1] == b'blob' and int(fields[3]) <= LIMIT, 'unexpected object or file size')
        else:
            require(fields[2] == b'0', 'unmerged index')
        entries[name] = fields[2 if tree else 1]
    require(len(entries) <= 512, 'unexpected inventory size')
    ids = b''.join(oid + b'\n' for oid in entries.values())
    if not tree:
        sizes = git('cat-file','--batch-check=%(objectsize)',data=ids).splitlines()
        require(all(int(size) <= LIMIT for size in sizes), 'oversized staged file')
    objects = io.BytesIO(git('cat-file','--batch',data=ids))
    result = {}
    for name, oid in entries.items():
        key, kind, size = objects.readline().split()
        require(key == oid and kind == b'blob', 'invalid Git object')
        result[name] = objects.read(int(size))
        require(objects.read(1) == b'\n', 'invalid Git batch')
    return result

def history():
    require(git('rev-parse','--is-shallow-repository').strip() == b'false', 'full history required')
    refs = git('for-each-ref','--format=%(objecttype) %(refname)').decode().splitlines()
    for ref in refs:
        require(ref.startswith('commit ') and not scan_text(ref), 'review ref metadata or annotated tag')
    commits = git('rev-list','--all','HEAD').decode().splitlines()
    seen = set()
    for revision in commits:
        commit = git('cat-file','commit',revision).decode('utf8')
        require(not scan_text(commit), 'review the author, committer or message of a commit')
        tree = commit.splitlines()[0].split()[1]
        if tree not in seen and tree != INITIAL:
            verify(git_files(tree))
        seen.add(tree)
    print(len(commits), 'commits checked, including identities and messages')

def render(files):
    verify(files)
    result = io.BytesIO()
    with zipfile.ZipFile(result, 'w') as archive:
        for name in sorted(files):
            content = canonical(name,files[name])
            if name.endswith('.cmd'):
                content = content.replace(b'\n',b'\r\n')
            entry = zipfile.ZipInfo('SpokenMark/'+name, (1980,1,1,0,0,0))
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            # Stored entries keep the exact archive independent of zlib versions.
            archive.writestr(entry, content)
    return result.getvalue()

def verify_zip(blob, files):
    require(blob == render(files), 'archive differs from approved content, names or metadata')
    with zipfile.ZipFile(io.BytesIO(blob)) as archive:
        require(not archive.comment and archive.testzip() is None, 'invalid archive')
        require(len(archive.infolist()) == len(files), 'unexpected ZIP inventory')
        for item in archive.infolist():
            require(not item.extra and not item.comment, 'unexpected ZIP metadata')
            name = item.filename.removeprefix('SpokenMark/')
            require(canonical(name,archive.read(item)) == canonical(name,files[name]), 'ZIP content mismatch')

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--staged', action='store_true')
    parser.add_argument('--history', action='store_true')
    parser.add_argument('--export', type=Path, help='Create a fresh ZIP and checksum from a clean HEAD')
    parser.add_argument('--archive', type=Path, help='Verify released ZIP against the current commit')
    parser.add_argument('--hash', dest='file', help='Print the review hash of one inspected source file')
    args = parser.parse_args()
    require(sum(bool(v) for v in (args.file,args.staged,args.export,args.archive)) <= 1, 'select one source mode')
    if args.file:
        print(digest(args.file,read_file(ROOT,args.file)))
        return
    if args.history or args.export:
        history()
    files = git_files('HEAD' if args.archive or args.export else None)
    verify(files)
    if not args.staged and not args.archive:
        work = {name:read_file(ROOT,name) for name in files}
        verify(work)
        require(all(canonical(n,b)==canonical(n,work[n]) for n,b in files.items()), 'unstaged changes')
    if args.export:
        require(not git('status','--porcelain','--untracked-files=all'), 'clean source checkout required')
        dest = args.export
        sidecar = Path(str(dest)+'.sha256')
        require(dest.name == 'SpokenMark-sources.zip' and not dest.exists() and not sidecar.exists(),
                'use a fresh directory and the name SpokenMark-sources.zip')
        blob = render(files)
        verify_zip(blob,files)
        dest.parent.mkdir(parents=True,exist_ok=True)
        with dest.open('xb') as f:
            f.write(blob)
        verify_zip(dest.read_bytes(),files)
        with sidecar.open('x',encoding='ascii',newline='\n') as f:
            f.write(hashlib.sha256(blob).hexdigest()+'  '+dest.name+'\n')
    if args.archive:
        require(args.archive.stat().st_size == len(render(files)), 'unexpected archive size')
        blob = args.archive.read_bytes()
        verify_zip(blob,files)
        expected = hashlib.sha256(blob).hexdigest()+'  '+args.archive.name
        require(Path(str(args.archive)+'.sha256').read_text('ascii').strip() == expected, 'checksum mismatch')
    print(len(files),'reviewed files, no policy violations')

if __name__ == '__main__':
    try:
        main()
    except Rejected as exc:
        sys.exit('Source check failed: '+str(exc))
    except (OSError,ValueError,KeyError,subprocess.CalledProcessError,zipfile.BadZipFile):
        sys.exit('Source check failed. Verify the checkout, Git objects and local files.')
