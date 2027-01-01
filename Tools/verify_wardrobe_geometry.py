"""Offline verification for owner-provided recovered outfit geometry and its checksum manifest."""
import hashlib,json,math,gzip
from pathlib import Path
root=Path(__file__).resolve().parents[1]/'Unity/Assets/Resources/Wardrobe'
d=root/'Geometry'
for line in (root/'GeometrySHA256.txt').read_text().splitlines():
 digest,name=line.split();assert hashlib.sha256((d/name).read_bytes()).hexdigest()==digest,name
catalog=json.loads((d/'catalog.json').read_text())['outfits']
assert len(catalog)==14 and len({x['id'] for x in catalog})==14
total=0;unique=set();verts=0
for e in catalog:
 if not e['parts']:continue
 p=json.loads(gzip.decompress((d/(e['id']+'.bytes')).read_bytes()))['parts'];assert len(p)==e['parts']
 for x in p:
  n=len(x['pos'])//3;assert n>100 and len(x['pos'])==len(x['norm'])==3*n and len(x['uv'])==2*n
  assert len(x['bones'])==len(x['weights'])==4*n and 0<=min(x['bones'])<=max(x['bones'])<65
  assert sum(x['cuts'])==len(x['tri']) and min(x['tri'])>=0 and max(x['tri'])<n and len(x['materials'])==len(x['cuts'])
  assert all(abs(sum(x['weights'][i:i+4])-1)<1e-4 for i in range(0,4*n,4))
  assert all(math.isfinite(v) and abs(v)<3 for v in x['pos'])
  assert all(math.isfinite(v) and abs(v)<=1.001 for v in x['norm'])
  total+=1;unique.add(x['source']);verts+=n
assert total==19 and len(unique)==18,(total,len(unique))
print(f'Wardrobe verified: {len(catalog)} original templates, {total} recovered renderers, {len(unique)} distinct mesh IDs, {verts} vertices; 65-bone weights, indices, bounds and checksums pass.')
