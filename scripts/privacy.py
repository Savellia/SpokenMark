"""Local source policy shared by offline builds and release checks. No network I/O."""
import hashlib
import re
import stat
import unicodedata
from pathlib import Path
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[1]
LIST = 'scripts/public-files.txt'
LIMIT = 4_000_000
SAFE_PATH = re.compile(
    r'(?:LICENSE|\.git(?:ignore|attributes)|[A-Z_]+\.md|dependencies\.lock\.json|'
    r'\.github/(?:workflows/[\w-]+\.yml|ISSUE_TEMPLATE/[\w-]+\.(?:md|yml)|pull_request_template\.md)|'
    r'artwork/(?:mark-(?:44|50|150|256|512)\.png|spokenmark\.svg)|docs/(?:[\w-]+\.md|images/[\w-]+\.png)|'
    r'licenses/(?:[\w.-]+\.txt|FLAC-COPYING\.(?:GPL|Xiph|LGPL|FDL))|packaging/(?:AppxManifest\.xml|signpath-(?:application|installer)\.xml|portable-files\.txt|store-accelerator\.txt)|'
    r'(?:src|scripts|tests)/(?:mcp/|mcp/minilm/|remote/|remote/stage/)?'
    r'(?:[\w-]+\.(?:py|cs|ps1|cpp|cmd|cjs|mjs|patch)|(?:LICENSE-[\w-]+|License|accelerator|public-files)\.txt|setup-lock\.json|SpokenMark\.ico))',
    re.ASCII)
FIXTURES = {
    'Meet_2026-12-19_10-20-30-333', 'Meet_2026-12-22_08-15-00-000',
    'Teams_2026-12-18_09-10-11-222', 'Teams_2026-12-19_09-09-10-011',
    'Manuel_2026-12-20_07-05-55',
}
MEETING = re.compile(r'(?i)\b(?:teams|meet|manuel)_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d(?:-\d{3})?\b')
MAIL = re.compile(r'(?i)[a-z0-9._%+-]+@([a-z0-9.-]+\.[a-z]{2,})\b')
RULES = {
    'home path': r'(?:[a-z]:)?[\\/]+(?:users|home|documents and settings)[\\/]+[^\s\\/]+',
    'UNC path': r'(?<![\\\w])\\\\[a-z0-9][\w.-]+\\(?:users|share|profiles|home)\\',
    'personal relay': r'(?<![a-z0-9.-])(?!(?:spokenmark-test-only|[a-z0-9-]+\.example)\.)(?:[a-z0-9-]+\.)+(?:workers\.dev|trycloudflare\.com)\b',
    'invite': r'(?:meet\.google\.com/[a-z]{3}-[a-z]{4}-[a-z]{3}|teams\.microsoft\.com/l/meetup-join/|teams\.live\.com/meet/)\S*',
    'key': r'-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----',
    'provider token': r'\b(?:gh[pousr]_|github_pat_|sk-(?:proj-)?|AKIA|ASIA|xox[bp]-|AIza|glpat-|npm_|hf_|ya29\.|cfat_)[a-z0-9_-]{16,}',
    'token': r'\bBearer\s+(?!resource_metadata=)[a-z0-9._~+/-]{16,}|\beyJ[\w-]{8,}\.[\w-]{8,}\.[\w-]{8,}',
    'inline credential': r'(?:secret|auth_token|access_token|refresh_token|password|passwd|api[_-]?key|client_secret|private_key|accountkey|connectionstring)["\x27]?\s*[:=]\s*(?!\w+\.(?:client_secret|refresh_token|access_token)\b)["\x27]?[a-z0-9._+/=-]{12,}',
    'credential URL': r'https?://[a-z0-9._%+-]+:[^/\s@]+@|[?&](?:access_token|api_key|sig|token|key|password|code)=[a-z0-9._+/%~-]{14,}',
    'French phone number': r'(?<!\d)(?:\+33[ .-]?[1-9]|0[1-79])(?:[ .-]?\d{2}){4}(?!\d)',
    'invisible character': r'[\u200B-\u200F\u202A-\u202E\u2066-\u2069]',
}
PATTERNS = {name: re.compile(pattern, re.I) for name, pattern in RULES.items()}

class Rejected(Exception):
    """Report only rule names and known public file names. Never echo leaked values."""

def require(value, message):
    if not value:
        raise Rejected(message)

def canonical(name, data):
    if name.endswith(('.png', '.ico')):
        return data
    return data.replace(b'\r\n', b'\n')

def digest(name, data):
    return hashlib.sha256(canonical(name, data)).hexdigest()

def validate_path(name):
    require(SAFE_PATH.fullmatch(name) and '..' not in name, 'unexpected source path')

def read_file(root, name):
    validate_path(name)
    p = root
    for part in name.split('/'):
        p = p / part
        attr = p.lstat()
        require(not stat.S_ISLNK(attr.st_mode) and not getattr(attr, 'st_file_attributes', 0) & 1024,
                'symlink or reparse point in source')
    require(stat.S_ISREG(attr.st_mode) and attr.st_size <= LIMIT, 'unexpected file type or size')
    return p.read_bytes()

def parse_list(data):
    entries = {}
    seen = set()
    for line in canonical(LIST, data).decode('ascii').splitlines(keepends=True):
        m = re.fullmatch(r'([a-f0-9]{64})  ([!-~]+)\n', line)
        require(m, 'invalid source manifest')
        checksum, name = m.groups()
        validate_path(name)
        require(name != LIST and name.lower() not in seen, 'duplicate or recursive source manifest')
        entries[name] = checksum
        seen.add(name.lower())
    require(list(entries) == sorted(entries) and 'LICENSE' in entries, 'incomplete or unsorted manifest')
    return entries

def scan_text(text, name=''):
    # Decode common escaped paths and URLs. Keep values out of all diagnostics.
    normalized = unicodedata.normalize('NFKC', unquote(unquote(text))).replace(r'\/','/')
    hits = {key for key, pattern in PATTERNS.items() if pattern.search(normalized)}
    if any(m.group() not in FIXTURES for m in MEETING.finditer(normalized)):
        hits.add('meeting identifier')
    for m in MAIL.finditer(normalized):
        domain = m.group(1).lower()
        if domain not in {'example.test', 'example.org', 'example.com', 'spokenmark.invalid',
                          'users.noreply.github.com', 'noreply.github.com'}:
            hits.add('email address')
    return hits

def check_content(name, data, expected, strict=True):
    validate_path(name)
    require(len(data) <= LIMIT, 'size limit exceeded')
    pinned = digest(name, data) == expected
    # Images and original third-party attribution notices were reviewed byte-for-byte.
    notice = name.startswith('licenses/') or name.endswith('/License.txt') or '/LICENSE-' in name
    if notice or name.endswith(('.ico', '.png', '.svg')):
        require(pinned, 'review required for changed artwork or upstream notice')
        return
    require(b'\x00' not in data, 'binary content in text file')
    hits = scan_text(data.decode('utf-8-sig'), name)
    require(not hits, 'review required for ' + ', '.join(sorted(hits)))
    if strict:
        require(pinned, 'source differs from reviewed bytes')

def verify(files, strict=True, manifest=None):
    if manifest is None:
        require(LIST in files, 'missing source manifest')
        manifest = parse_list(files[LIST])
    require(set(files) - {LIST} == set(manifest), 'file list differs from reviewed inventory')
    for name, expected in manifest.items():
        try:
            check_content(name, files[name], expected, strict)
        except Rejected as exc:
            raise Rejected(f'{name} - {exc}') from None

def source_files(root=ROOT, strict=True):
    raw = read_file(root, LIST)
    manifest = parse_list(raw)
    files = {name:read_file(root, name) for name in manifest}
    files[LIST] = raw
    verify(files, strict)
    return files
