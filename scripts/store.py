"""Build a Store candidate in a clean folder and verify it without installing it."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
from xml.etree import ElementTree as ET
import zipfile

from signing import ROOT, require, version

def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest()

def verify(package, build, assigned=None):
    expected = json.loads((build/'inventory.json').read_text('utf8'))
    allowed=set((ROOT/'packaging/portable-files.txt').read_text('ascii').splitlines())
    if (build/'store-accelerated.sha256').is_file():
        require(not (build/'release.sha256').exists(),'Conflicting Store profiles')
        allowed.update((ROOT/'packaging/store-accelerator.txt').read_text('ascii').splitlines())
    require(set(expected)==allowed,'Unreviewed Store files')
    del expected['SpokenMark-Install.exe']
    expected['SpokenMark-Startup.exe'] = sha(build/'SpokenMark-Startup.exe')
    for n in (44,50,150):
        expected[f'Assets/mark-{n}.png'] = sha(ROOT/f'artwork/mark-{n}.png')
    expected['AppxManifest.xml'] = sha(build/'AppxManifest.xml')
    checksum = sha(package)
    require(package.with_suffix('.msix.sha256').read_text('ascii').strip().lower() ==
            checksum + '  ' + package.name.lower(), 'Package checksum mismatch')
    with zipfile.ZipFile(package) as z:
        names = z.namelist()
        require(len(names) == len(set(names)) and
                set(names) == set(expected) | {'AppxBlockMap.xml', '[Content_Types].xml'},
                'Unexpected MSIX inventory')
        for path, digest in expected.items():
            with z.open(path) as f:
                require(hashlib.file_digest(f,'sha256').hexdigest() == digest, 'Payload mismatch in '+path)
        xml = ET.fromstring(z.read('AppxManifest.xml'))
        ident = xml.find('{*}Identity')
        require(ident.get('Version') == version() and ident.get('ProcessorArchitecture') == 'x64',
                'Version or architecture mismatch')
        fields = dict(Name=ident.get('Name'), Publisher=ident.get('Publisher'),
                      PublisherDisplayName=xml.findtext('{*}Properties/{*}PublisherDisplayName'))
        if assigned is None:
            assigned = dict(Name='SpokenMark.Desktop',Publisher='CN=SpokenMark',
                            PublisherDisplayName='SpokenMark contributors')
        require(fields == assigned, 'Unexpected identity')
        require({n.get('Name') for n in xml.find('{*}Capabilities')} == {'microphone','runFullTrust'},
                'Unexpected capabilities')
        require(xml.find('.//{*}Application').get('Executable') == 'SpokenMark.exe' and
                xml.find('.//{*}Extension').get('Executable') == 'SpokenMark-Startup.exe',
                'Unexpected startup configuration')
        aliases = xml.findall(".//{*}Extension[@Category='windows.appExecutionAlias']")
        require(len(aliases)==1 and aliases[0].get('Executable')=='SpokenMark-MCP.exe' and
                aliases[0].find('{*}AppExecutionAlias/{*}ExecutionAlias').get('Alias')=='spokenmark-mcp.exe',
                'Unexpected stdio alias')
        require(xml.find('.//{*}PackageDependency').get('Name')=='Microsoft.VCLibs.140.00.UWPDesktop',
                'Missing runtime')
        print('Verified', len(names), 'entries and package SHA-256', checksum)

if __name__ == '__main__':
    args = argparse.ArgumentParser()
    args.add_argument('--build-dir', type=Path, default=ROOT/'build')
    args.add_argument('--destination', type=Path, required=True)
    mode = args.add_mutually_exclusive_group(required=True)
    mode.add_argument('--preview', action='store_true')
    mode.add_argument('--identity', type=Path)
    opt = args.parse_args()
    build = opt.build_dir.resolve()
    target = opt.destination.resolve()
    assigned = None
    if opt.preview:
        prefix, flags = 'PREVIEW', ['-StorePreview']
    else:
        identity = opt.identity.resolve(strict=True)
        require(not identity.is_relative_to(ROOT) and not build.is_relative_to(ROOT) and
                not target.is_relative_to(ROOT), 'Keep Store submission files outside the public checkout')
        assigned = json.loads(identity.read_text('utf-8-sig'))
        prefix, flags = 'Store', ['-StoreIdentityPath',identity]
    subprocess.run(['pwsh','-NoProfile','-NonInteractive','-File',ROOT/'scripts/package.ps1',
                    '-BuildDir',build,'-Destination',target,*flags],check=True)
    package = target/f'{prefix}-SpokenMark-{version()}-x64.msix'
    verify(package,build,assigned)
    print('Unsigned preview only. Do not upload.' if opt.preview else
          'Check the identity against Partner Center and test on a clean Windows device before submission.')
