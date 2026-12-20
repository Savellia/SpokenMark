from pathlib import Path
import json,struct,hashlib
wd=Path(__file__).parent
b=(wd/'minilm'/'tokenizer.json').read_bytes()
assert hashlib.sha256(b).hexdigest()=='b60b6b43406a48bf3638526314f3d232d97058bc93472ff2de930d43686fa441'
vocab=json.loads(b)['model']['vocab']
with (wd/'vocab.bin').open('wb') as f:
    f.write(struct.pack('<i',len(vocab)))
    for piece,score in vocab:
        raw=piece.encode('utf-8')
        f.write(struct.pack('<if',len(raw),score))
        f.write(raw)
