"""Create optional sampled NPC gait from original BasePed clips and matching avatar axes.
Uses only owner-supplied APK and the recovered checkpoint muscle clips.
"""
import sys,math,json,zipfile
from pathlib import Path
import UnityPy,numpy as np
from scipy.spatial.transform import Rotation
from recovered_pose_extras import retarget_frame, MAP
def q(v):return [v[a] for a in 'xyzw']
def main(apk,models,motions,out):
 e=UnityPy.load(zipfile.ZipFile(apk).read('assets/bin/Data/data.unity3d'))
 names=json.loads((models/'index.json').read_text())['names']
 clips={'idle':1782,'walk':1834,'run':1829}
 refs={k:json.loads((motions/f'{i}.json').read_text()) for k,i in clips.items()}
 out.mkdir(exist_ok=True,parents=True);done=set()
 for o in e.objects:
  if o.type.name!='Avatar':continue
  d=o.read_typetree();name=d['m_Name'].removesuffix('Avatar')
  if name not in names:continue
  h=d['m_Avatar']['m_Human']['data'];s=h['m_Skeleton']['data'];t=dict(d['m_TOS']);axes={}
  for id,n in zip(s['m_ID'],s['m_Node']):
   if n['m_AxesId']<0:continue
   a=s['m_AxesArray'][n['m_AxesId']];x=t[id].split(':')[-1]
   axes[x]=dict(pre=q(a['m_PreQ']),post=q(a['m_PostQ']),minimum=[a['m_Limit']['m_Min'][c] for c in 'xyz'],maximum=[a['m_Limit']['m_Max'][c] for c in 'xyz'],sign=[a['m_Sgn'][c] for c in 'xyz'])
  lods=json.loads((models/(name+'.json')).read_text())['lods'];rig=lods[0]['rig']
  assert [b['name'] for b in rig]==[b['name'] for b in lods[1]['rig']]
  assert len(axes)==22 and set(MAP)&set(axes)==set(MAP)&{b['name'] for b in rig}
  model={'rig':[dict(b,r=b['q']) for b in rig]};tracks=[]
  if name=='Male_06':
   print('Male_06: gait omitted; anatomical forward-kinematics validation did not pass.')
   continue
  def forward(qs):
   g=[]
   for j,b in enumerate(rig):
    a=np.eye(4);a[:3,:3]=Rotation.from_quat(qs[j*4:j*4+4]).as_matrix()*np.array(b['s']);a[:3,3]=b['p'];g.append(a if b['parent']<0 else g[b['parent']]@a)
   return {b['name']:g[j][:3,3] for j,b in enumerate(rig)}
  for k,id in clips.items():
   clip=refs[k];count=max(2,round(clip['frames']/clip['rate']*15));samples=[];feet=[]
   for i in range(count):
    f=round(i*(clip['frames']-1)/(count-1))
    qs=retarget_frame(model,axes,clip['values'][f*99:(f+1)*99])[:100]
    assert np.all(np.isfinite(qs)) and all(abs(sum(v*v for v in qs[j:j+4])-1)<.0001 for j in range(0,100,4))
    p=forward(qs);assert p['Head'][1]>p['Hips'][1]+.3
    assert p['LeftFoot'][1]<p['Hips'][1] and p['RightFoot'][1]<p['Hips'][1]
    feet.append(p['LeftFoot'][2]-p['RightFoot'][2]);samples+=qs
   if k in ('walk','run'):assert min(feet)<-.08 and max(feet)>.08,(name,k,feet)
   tracks.append(dict(name=k,source=id,frames=count,duration=clip['frames']/clip['rate'],rotations=[round(x,6) for x in samples]))
  (out/(name+'Motion.json')).write_text(json.dumps(dict(tracks=tracks),separators=(',',':')))
  done.add(name);print(name,'gait verified',[(x['name'],x['frames']) for x in tracks])
 assert set(names)-{"Male_06"}==done,done
if __name__=='__main__':main(*(Path(p) for p in sys.argv[1:]))
