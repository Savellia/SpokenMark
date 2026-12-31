"""Offline release checks. No credentials, real signing or upload."""
import hashlib
import json
from pathlib import Path
import re
import struct
import sys
import tempfile
import unittest
from unittest.mock import patch
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT/'scripts'))
import signing
import build

class Distribution(unittest.TestCase):
    def test_artifacts_match_project_binaries(self):
        inventory = (ROOT/'packaging/portable-files.txt').read_text().splitlines()
        self.assertEqual(sorted(signing.APP), sorted(p for p in inventory if Path(p).name.startswith('SpokenMark') and p.endswith('.exe')))
        for stage, names in [('application', signing.APP), ('installer', [signing.INSTALLER])]:
            doc = ET.parse(ROOT/f'packaging/signpath-{stage}.xml')
            files = doc.findall('{*}zip-file/{*}pe-file')
            self.assertEqual(sorted(f.get('path') for f in files), sorted(Path(p).name for p in names))
            for f in files:
                self.assertEqual(f.get('path'), f.get('original-filename'))
                self.assertEqual(f.get('product-name'), 'SpokenMark')
                self.assertEqual(f.get('product-version'), '${productVersion}')
                self.assertEqual(f.get('file-version'), '${fileVersion}')
                self.assertIsNotNone(f.find('{*}authenticode-sign'))

    def test_workflow_boundaries(self):
        sign = (ROOT/'.github/workflows/sign.yml').read_text()
        self.assertEqual(sign.count('secrets.SIGNPATH_API_TOKEN'), 2)
        self.assertIn("github.ref == 'refs/heads/main'", sign)
        self.assertIn("vars.SIGNPATH_ENABLED == 'true'", sign)
        self.assertNotIn('write', sign)
        self.assertNotIn('pull_request', sign)
        self.assertIn('environment: signpath', sign)
        steps = ['signing.py prepare','slug: application','--signed-dir signed-app',
                 'slug: installer','signing.py finish','verified-release/']
        positions = [sign.index(s) for s in steps]
        self.assertEqual(positions, sorted(positions))
        for action in re.findall(r'uses: (\S+)', sign):
            self.assertRegex(action, r'@[0-9a-f]{40}$')
        workflow = (ROOT/'.github/workflows/package.yml').read_text()
        self.assertNotRegex(workflow, r'SpokenMark-\d+\.')
        self.assertIn('env.MSIX_NAME', workflow)

    def test_msix_version(self):
        source = (ROOT/'src/Version.cs').read_text('utf8')
        release = signing.version()
        self.assertRegex(release, r'^\d+\.\d+\.\d+\.0$')
        self.assertIn(f'AssemblyFileVersion("{release}")', source)
        self.assertIn(f'AssemblyInformationalVersion("{release[:-2]}")', source)
        tree = ET.parse(ROOT/'packaging/AppxManifest.xml')
        self.assertEqual({'en-US','fr-FR'},{e.get('Language') for e in tree.findall('.//{*}Resource')})
        self.assertEqual(tree.find('.//{*}PackageDependency').get('Name'),'Microsoft.VCLibs.140.00.UWPDesktop')

    def test_store_acceleration_is_explicit(self):
        names=['packaging/portable-files.txt','packaging/store-accelerator.txt']
        inputs={n:(ROOT/n).read_bytes() for n in names}
        base,extra=[inputs[n].decode('ascii').splitlines() for n in names]
        self.assertIn('Whisper/Fast/spokenmark-engine.exe',extra)
        self.assertIn('Whisper/whisper-cli.exe',base)
        self.assertEqual(build.release_profile(inputs,base,False),'release.sha256')
        self.assertEqual(build.release_profile(inputs,base+extra,True),'store-accelerated.sha256')
        for files,acc in [(base+extra,False),(base,True),(base+extra[:-1],True),(base+extra+['cache.blob'],True)]:
            with self.assertRaises(RuntimeError):
                build.release_profile(inputs,files,acc)

    def test_native_path_guard(self):
        build.check_native_paths(b'ggml whisper.cpp OpenVINO',ROOT)
        for path in (str(ROOT.resolve()),str(Path.home()),'/'+'Users'+'/example/build','\\'+'Users'+'\\example\\build'):
            for encoding in ('utf8','utf-16le'):
                with self.assertRaises(RuntimeError):
                    build.check_native_paths(path.encode(encoding),ROOT)

    def test_binary_boundaries(self):
        for magic, off in [(0x10b,128),(0x20b,144)]:
            data = bytearray(509)
            data[:2] = b'MZ'
            struct.pack_into('<I',data,60,128)
            data[128:132] = b'PE\0\0'
            struct.pack_into('<H',data,152,magic)
            result = data + bytes(3) + bytes(16)
            struct.pack_into('<II',result,152+off,512,16)
            result[152+64] = 12
            signing.same_image(data,result)
            for i in [0,61,151,152+off,445,510]:
                changed = result.copy()
                changed[i] ^= 1
                with self.assertRaises(ValueError):
                    signing.same_image(data,changed)
            for bad in [data,result[:-1],result+b'0']:
                with self.assertRaises(ValueError):
                    signing.same_image(data,bad)

    def test_reject_incomplete_or_extra(self):
        with tempfile.TemporaryDirectory() as tmp:
            d = Path(tmp)
            for item in [None,'foreign.dll']:
                if item: (d/item).write_bytes(b'test')
                with self.assertRaises(ValueError):
                    signing.verified('application',d,d)

    def test_final_checksum_uses_verified_bytes(self):
        with tempfile.TemporaryDirectory() as tmp:
            d = Path(tmp)
            with patch.object(signing,'verified',return_value={signing.INSTALLER:b'fixture'}):
                signing.finish(d,d,d/'result')
            exe = d/'result'/signing.INSTALLER
            self.assertEqual(exe.read_bytes(),b'fixture')
            self.assertEqual((exe.parent/(exe.name+'.sha256')).read_text(),hashlib.sha256(b'fixture').hexdigest()+'  '+exe.name+'\n')

if __name__ == '__main__':
    unittest.main()
