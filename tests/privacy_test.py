"""Offline release checks. All failure cases are constructed in memory or a temporary folder."""
import io
from pathlib import Path
import tempfile
import sys
import unittest
import zipfile

sys.dont_write_bytecode = True
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'scripts'))
from privacy import LIST, Rejected, digest, parse_list, scan_text, source_files, verify
from audit import render, verify_zip

class PrivacyTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.files = source_files()
        cls.archive = render(cls.files)

    def test_patterns(self):
        domain = 'private' + '.workers.dev'
        user = 'ExampleUser'
        cases = [
            'C:' + '/'+'Users/' + user + '/data', '/'+'home/' + user, 'C:%5C'+'Users%5C'+user,
            'D:' + '\\\\'+'Users\\\\' + user, 'user'+'@'+'example.net',
            'github_'+'pat_'+'x'*26, 'sk-'+'proj-'+'x'*32,
            'Authorization: Bearer '+'x'*35, 'access_token='+'x'*20,
            '-----BEGIN '+'PRIVATE KEY-----', 'https://'+domain+'/mcp',
            'https://meet.'+'google.com/'+'abc-defg-hij',
            'Teams_'+'2020-01-01_01-02-03-123', 'Manuel_'+'2020-01-01_01-02-03',
            'https://site.test/?token='+'a'*28, 'test' + chr(0x202e),
            '06'+'11'*4, 'https://'+'example:'+'fake'+'@example.test/'
        ]
        for number, case in enumerate(cases):
            with self.subTest(case=number):
                self.assertTrue(scan_text(case))

    def test_injected_files(self):
        for name in ['docs/images/note.png','MCP/profile.dat','licenses/private.txt',
                     'src/remote/stage/.env','src/mcp/personal.cs','../outside','Audio/mix.wav',
                     'spokenmark.mcp.json','docs/transcript.md','.git/config']:
            with self.subTest(path=name), self.assertRaises(Rejected):
                render({**self.files,name:b'test'})

    def test_changed_files(self):
        for name in ('README.md','src/Install.cs','docs/images/Partage.png','src/SpokenMark.ico',
                     'licenses/SDL2.txt','src/remote/stage/setup-lock.json'):
            with self.subTest(path=name), self.assertRaises(Rejected):
                verify({**self.files,name:self.files[name]+b' changed'})

    def test_not_even_a_new_hash_permits_a_detectable_secret(self):
        updated = self.files.copy()
        updated['README.md'] += ('\nAuthorization: Bearer '+'x'*40).encode()
        entries = parse_list(updated[LIST])
        entries['README.md'] = digest('README.md',updated['README.md'])
        with self.assertRaises(Rejected):
            verify(updated,manifest=entries)

    def test_injected_archive(self):
        verify_zip(self.archive,self.files)
        self.assertEqual(self.archive,render(dict(reversed(self.files.items()))))
        for mode in ('comment','extra','trailing'):
            stream = io.BytesIO(self.archive)
            with zipfile.ZipFile(stream,'a') as z:
                if mode=='comment':
                    z.comment=b'private'
                if mode=='extra':
                    z.writestr('SpokenMark/private.txt','private')
            with self.assertRaises(Rejected):
                verify_zip(stream.getvalue()+(b'x' if mode=='trailing' else b''),self.files)

    def test_untracked_files_never_enter_build_snapshot(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp)
            for name,data in self.files.items():
                target=root/name
                target.parent.mkdir(parents=True,exist_ok=True)
                target.write_bytes(data)
            for directory in ['src/remote/stage','docs/images','licenses']:
                (root/directory/'.env').write_text('synthetic',encoding='utf8')
            self.assertEqual(source_files(root), self.files)
            (root/'README.md').unlink()
            with self.assertRaises(OSError):
                source_files(root)

    def test_bad_inventory(self):
        for name in ('../secret','README.md','src/PRIVATE.env'):
            with self.assertRaises(Rejected):
                parse_list(self.files[LIST]+('0'*64+'  '+name+'\n').encode())

    def test_standard_install_scope(self):
        names = self.files['packaging/portable-files.txt'].decode().splitlines()
        self.assertEqual(names,sorted(set(names)))
        self.assertIn('Whisper/ggml-large-v3-turbo.bin',names)
        for name in names:
            self.assertNotIn('audio', name.lower().split('/'))
            self.assertFalse(any(tag in name.lower() for tag in
                ['/fast/', '.env', '.mcp.json','profile.dat','/testbin/', 'encoder-openvino',
                 '.flac','.wav','transcript','endpoint.txt','secret','/cache/','../']))

if __name__ == '__main__':
    unittest.main()
