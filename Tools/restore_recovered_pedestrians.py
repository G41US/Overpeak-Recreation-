"""Hydrate only the checked-in visual NPC mesh/texture pack."""
from pathlib import Path
import hashlib,io,json,zipfile
root=Path(__file__).resolve().parent.parent
pack=root/'AssetPacks/Pedestrians'
data=b''.join(p.read_bytes() for p in sorted(pack.glob('NPC-Recovered.zip.part-*')))
expected=(pack/'SHA256SUMS').read_text().split()[0]
assert hashlib.sha256(data).hexdigest()==expected,'NPC pack checksum mismatch'
target=root/'Unity/Assets/Resources/RecoveredPedestrians';target.mkdir(parents=True,exist_ok=True)
with zipfile.ZipFile(io.BytesIO(data)) as z:
 index=json.loads(z.read('index.json'));names=index['names'];assert len(names)==11
 expected_files={'index.json'}|{n+ext for n in names for ext in ('.json','.png')}
 assert set(z.namelist())==expected_files
 for n in names:
  v=json.loads(z.read(n+'.json'));assert len(v['lods'])==2
  for d in v['lods']:
   assert len(d['rig'])==25 and len(d['bind'])==400 and max(d['bones'])<25
   vcount=len(d['pos'])//3
   assert len(d['weights'])==len(d['bones'])==vcount*4
   assert max(d['tri'])<vcount
 for name in expected_files:(target/name).write_bytes(z.read(name))
 print('PeakPed: staged 11 exact original civilian models, 22 skinned mesh LODs, 25 bones each, original textures.')

# Optional original gait samples; absence preserves the procedural fallback.
motion_pack=root/'AssetPacks/PedestrianMotions'
if motion_pack.exists():
 motion_bytes=b''.join(p.read_bytes() for p in sorted(motion_pack.glob('NPC-Gait.zip.part-*')))
 assert hashlib.sha256(motion_bytes).hexdigest()==(motion_pack/'SHA256SUMS').read_text().split()[0]
 with zipfile.ZipFile(io.BytesIO(motion_bytes)) as z:
  files={n+'Motion.json' for n in names if n!='Male_06'}
  assert set(z.namelist())==files
  for file in files:
   p=json.loads(z.read(file));assert [x['source'] for x in p['tracks']]==[1782,1834,1829]
   for x in p['tracks']:assert len(x['rotations'])==x['frames']*25*4
  for file in files:(target/file).write_bytes(z.read(file))
 print('PeakPed: sampled original Idle/Walk/RunPanic gait installed for ten civilians; one procedural fallback.')

# 1.0.6 sampled original BasePed actions; optional for existing gait-only checkouts.
action_pack=root/'AssetPacks/PedestrianActions'
if action_pack.exists():
 action_bytes=b''.join(p.read_bytes() for p in sorted(action_pack.glob('NPC-Actions.zip.part-*')))
 assert hashlib.sha256(action_bytes).hexdigest()==(action_pack/'SHA256SUMS').read_text().split()[0]
 ids=[1823,1778,1779,1780,1775,1776,1777,1832,1827,1783,1784,1844,1845,1846,1847,1848,1849,1850,1851,1835,1843,1854,1855,1856,1853]
 with zipfile.ZipFile(io.BytesIO(action_bytes)) as z:
  files={n+'Actions.json' for n in names if n!='Male_06'}
  assert set(z.namelist())==files
  for file in files:
   p=json.loads(z.read(file));assert [x['source'] for x in p['tracks']]==ids
   for x in p['tracks']:assert x['frames']>=2 and x['duration']>0 and len(x['rotations'])==x['frames']*25*4
  for file in files:(target/file).write_bytes(z.read(file))
 print('PeakPed: staged 25 original BasePed action samples including seated poses for ten validated civilian rigs.')

# Dedicated original NPC_Grab_LP samples, not mixed into the 25 existing actions.
# The raw curves and original avatar axes were decoded from the supplied APK;
# decoder agreed with the existing losecontrol_1889 fixture (max channel error <6e-6).
import gzip,math
from recovered_pose_extras import retarget_frame
with gzip.open(root/'Tools/recovered_carry_samples.json.gz','rt') as fp:
 carry=json.load(fp)
clip=carry['npc'];assert clip['frames']==30 and clip['rate']==15 and len(clip['values'])==clip['frames']*99
for n in names:
 if n=='Male_06':continue # the previously rejected anatomical rig has an authored fallback
 rig=json.loads((target/(n+'.json')).read_text())['lods'][0]['rig']
 axes=carry['axes'][n];assert len(axes)==22
 model={'rig':[dict(b,r=b['q']) for b in rig]}
 poses=[]
 for i in range(clip['frames']):
  frame=retarget_frame(model,axes,clip['values'][i*99:(i+1)*99])[:100]
  assert len(frame)==100 and all(math.isfinite(v) for v in frame)
  assert all(abs(sum(v*v for v in frame[j:j+4])-1)<.0001 for j in range(0,100,4))
  poses.extend(round(x,6) for x in frame)
 track=dict(name='hero_grab_reaction',source=1768,frames=clip['frames'],duration=(clip['frames']-1)/clip['rate'],rotations=poses)
 (target/(n+'Carry.json')).write_text(json.dumps(dict(tracks=[track]),separators=(',',':')))
print('PeakPed: original NPC_Grab_LP #1768 carry responses, ten validated rigs')
