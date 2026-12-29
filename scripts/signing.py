"""Prepare explicit SignPath inputs. Verify the signed results before use."""
import argparse
import hashlib
import json
import struct
import subprocess
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
APP = ('SpokenMark.exe', 'SpokenMark-Install.exe', 'SpokenMark-MCP.exe',
       'SpokenMark-Search.exe', 'MCP/SpokenMark-Vectors.exe')
INSTALLER = 'SpokenMark-Setup-x64.exe'

def require(ok, message):
    if not ok:
        raise ValueError(message)

def version():
    return ET.parse(ROOT/'packaging/AppxManifest.xml').getroot().find('{*}Identity').get('Version')

def read(path):
    require(path.is_file() and path.stat().st_size < 8_000_000 and
            not any(getattr(p.lstat(), 'st_file_attributes', 0) & 1024 for p in (path, *path.parents)),
            'Missing, oversized or redirected executable')
    return path.read_bytes()

def prepare(build, destination):
    inventory = json.loads((build/'inventory.json').read_text('utf8'))
    require((build/'release.sha256').read_text('ascii').strip() ==
            hashlib.sha256((ROOT/'scripts/public-files.txt').read_bytes()).hexdigest(), 'Rebuild first')
    destination.mkdir(parents=True, exist_ok=False)
    for name in APP:
        data = read(build/'outputs'/name)
        require(hashlib.sha256(data).hexdigest() == inventory[name], 'Unexpected build input')
        (destination/Path(name).name).write_bytes(data)

def same_image(original, signed):
    # Authenticode can update the checksum and certificate directory, then append
    # a certificate table. Every other original byte must match the CI build.
    require(original[:2] == b'MZ' and len(original) >= 64, 'Expected a Windows executable')
    pe = struct.unpack_from('<I', original, 60)[0]
    opt = pe + 24
    require(original[pe:pe+4] == b'PE\0\0' and opt+152 <= len(original) < len(signed),
            'Missing PE header or signature')
    magic = struct.unpack_from('<H', original, opt)[0]
    require(magic in (0x10b, 0x20b), 'Unknown PE format')
    directory = opt + (128 if magic == 0x10b else 144)
    require(original[directory:directory+8] == bytes(8), 'Already signed input')
    offset, size = struct.unpack_from('<II', signed, directory)
    require(offset == (len(original)+7)//8*8 and size >= 8 and size+offset == len(signed)
            and signed[len(original):offset] == bytes(offset-len(original)), 'Invalid certificate table')
    require(signed[:opt+64] == original[:opt+64] and
            signed[opt+68:directory] == original[opt+68:directory] and
            signed[directory+8:len(original)] == original[directory+8:], 'Signed program differs from build')

def verified(kind, original, folder):
    names = APP if kind == 'application' else (INSTALLER,)
    require(sorted(p.name for p in folder.iterdir()) == sorted(Path(n).name for n in names),
            'Incorrect set of signed files')
    result = {}
    for name in names:
        path = folder/Path(name).name
        data = read(path)
        same_image(read(original/name), data)
        subprocess.run(['pwsh', '-NoProfile', '-NonInteractive', '-File', ROOT/'scripts/verify-signature.ps1',
                        path.absolute(), version(), hashlib.sha256(data).hexdigest()], check=True)
        result[name] = data
    return result

def finish(original, signed, destination):
    data = verified('installer', original, signed)[INSTALLER]
    destination.mkdir(parents=True, exist_ok=False)
    (destination/INSTALLER).write_bytes(data)
    (destination/(INSTALLER+'.sha256')).write_text(
        hashlib.sha256(data).hexdigest()+'  '+INSTALLER+'\n', encoding='ascii', newline='\n')

if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('action', choices=['prepare', 'finish'])
    args = parser.parse_args()
    if args.action == 'prepare':
        prepare(ROOT/'build', ROOT/'unsigned-app')
    else:
        finish(ROOT/'unsigned-setup', ROOT/'signed-setup', ROOT/'verified-release')
