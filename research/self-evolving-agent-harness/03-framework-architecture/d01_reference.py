"""Read only the pinned, locally accepted D-01 package; no dataset access."""
import hashlib, json, zipfile, types
from pathlib import Path
PACKAGE='cc8eae6a1bbf754507d2ccbd89d871552a4596246d6c97955e691ef768827e41'
FILES={'CASE_SCHEMA_v0.1.json':'ccc20344cfe05a23b998510b3e11e96fa80ca3dc38b93dd0df35347e609d81cb','validate_dataset.py':'1cd7296f767aa8000727d81f789a8d6c1530a4d590e9569cd470375fd625a982'}
def load_reference(path):
    if hashlib.sha256(Path(path).read_bytes()).hexdigest()!=PACKAGE: raise ValueError('package mismatch')
    with zipfile.ZipFile(path) as z:
        prefix='D01_Accepted_Reference/'
        sums=dict((name,h) for h,name in (line.split() for line in z.read(prefix+'SHA256SUMS.txt').decode().splitlines()))
        data={name:z.read(prefix+name) for name in FILES}
        if any(sums.get(n)!=h or hashlib.sha256(data[n]).hexdigest()!=h for n,h in FILES.items()): raise ValueError('reference mismatch')
    module=types.ModuleType('accepted_d01_validator')
    exec(compile(data['validate_dataset.py'],'accepted_d01_validator','exec'),module.__dict__)
    return json.loads(data['CASE_SCHEMA_v0.1.json']),module
