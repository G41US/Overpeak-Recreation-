"""Recover original 0.72 outfit meshes from the owner-supplied XAPK.
Only named renderers/visual textures are extracted, never APK executable/audio/video.
Canonical weighted bind conversion maps verified source bone names to the recovered 65-bone rig.
Run restore_recovered_hero.py first; requires UnityPy, numpy, scipy."""
import argparse,io,json,zipfile,hashlib,gzip
from pathlib import Path
import UnityPy
import numpy as np
from scipy.spatial.transform import Rotation
from UnityPy.helpers.MeshHelper import MeshHandler
ROOT=Path(__file__).resolve().parents[1]
# Source templates; Conqueror is the display name of PeakGlory.
OUTFITS={
'default':(6814,[],True,True,True),'blank':(6812,[],True,True,True),
'bleak':(6818,[],True,True,True),'conqueror':(6822,[24100,24056,24026],False,False,False),
'cosmic':(6811,[],True,True,True),'doomed':(6821,[24035,23962],False,False,False),
'jfieldway':(6816,[24023],True,False,False),'mightypeak':(6815,[23970],True,True,False),
'outlander':(6813,[24001,24037],True,False,False),'peak2099':(6820,[23960,24059],True,False,False),
'peakburn':(6817,[24067,23985,24050],False,False,False),'peakclause':(6810,[24022],False,True,True),
'peakunit01':(6823,[23961,23980],True,False,False),'rogue':(6819,[23869,24048],True,False,False)
}
TEXTURES={577:'peakburn_cape',650:'warrior_cape',654:'hero_cape',731:'rogue_cape',739:'hood_cape'}
TEX_MATERIAL={270:'peakburn_cape',260:'warrior_cape',252:'hero_cape',259:'rogue_cape',258:'hood_cape'}
def main():
 p=argparse.ArgumentParser();p.add_argument('xapk',type=Path);a=p.parse_args()
 out=ROOT/'Unity/Assets/Resources/Wardrobe/Geometry';out.mkdir(parents=True,exist_ok=True)
 source=ROOT/'Unity/Assets/Resources/RecoveredFlight/Hero.json'
 rig=json.loads(source.read_text())['rig']
 G=[];idx={b['name']:i for i,b in enumerate(rig)}
 for b in rig:
  m=np.eye(4);m[:3,:3]=Rotation.from_quat(b['r']).as_matrix();m[:3,3]=b['p']
  G.append(m if b['parent']<0 else G[b['parent']]@m)
 with zipfile.ZipFile(a.xapk) as z:
  with zipfile.ZipFile(io.BytesIO(z.read('com.rusergames.overpeak.apk'))) as apk:e=UnityPy.load(apk.read('assets/bin/Data/data.unity3d'))
 obj={o.path_id:o for o in e.objects if o.assets_file.name=='resources.assets'}
 def read(p):return p.deref_parse_as_object()
 def mat(m):return np.array([[getattr(m,f'e{i}{j}') for j in range(4)] for i in range(4)])
 def flat(v):return np.round(v,6).ravel().tolist()
 catalog=[]
 for name,(source_id,renderers,hair,body,cape) in OUTFITS.items():
  parts=[]
  for rid in renderers:
   r=obj[rid].read();m=read(r.m_Mesh);gn=read(r.m_GameObject).m_Name
   bones=[idx.get(read(read(x).m_GameObject).m_Name,-1) if x.path_id else -1 for x in r.m_Bones]
   assert len(bones)==len(m.m_BindPose)
   for c in m.m_VertexData.m_Channels:c.dimension&=15
   h=MeshHandler(m);h.process()
   pos=np.asarray(h.m_Vertices,float);norm=np.asarray(h.m_Normals,float);uv=np.asarray(h.m_UV0,float)
   w=np.asarray(h.m_BoneWeights,float);bi=np.asarray(h.m_BoneIndices,int)
   w=w/w.sum(1)[:,None]
   bmap=np.array(bones)[bi]
   assert not np.any((bmap<0)&(w>1e-6)),gn
   bmap[bmap<0]=0
   M=np.asarray([G[j]@mat(b) if j>=0 else np.eye(4) for j,b in zip(bones,m.m_BindPose)])
   pos=np.einsum('nk,nkij,nj->ni',w,M[bi],np.pad(pos,((0,0),(0,1)),constant_values=1))[:,:3]
   N=M[:,:3,:3];N=np.linalg.inv(N).transpose(0,2,1)
   norm=np.einsum('nk,nkij,nj->ni',w,N[bi],norm);norm/=np.maximum(1e-8,np.linalg.norm(norm,axis=1))[:,None]
   groups=h.get_triangles();tri=[int(v) for group in groups for face in group for v in face];cuts=[len(g)*3 for g in groups]
   assert len(pos)==len(norm)==len(uv)==len(w)==len(bmap)
   assert np.isfinite(pos).all() and np.isfinite(norm).all() and np.max(np.abs(pos))<3
   assert np.min(tri)>=0 and np.max(tri)<len(pos)
   w=np.pad(w,((0,0),(0,4-w.shape[1])));bmap=np.pad(bmap,((0,0),(0,4-bmap.shape[1])))
   materials=[x.path_id for x in r.m_Materials]
   assert len(cuts)==len(materials),(gn,cuts,materials)
   iscape='cape' in gn.lower()
   parts.append(dict(name=gn,renderer=rid,source=m.object_reader.path_id,cape=iscape,
     pos=flat(pos),norm=flat(norm),uv=flat(uv),weights=flat(w),bones=bmap.ravel().tolist(),tri=tri,cuts=cuts,
     materials=[dict(source=x,texture=TEX_MATERIAL.get(x,'')) for x in materials]))
   print(name,gn,m.object_reader.path_id,len(pos),'vertices; bounds',pos.min(0).round(3),pos.max(0).round(3))
  catalog.append(dict(id=name,source=source_id,hair=hair,body=body,cape=cape,parts=len(parts)))
  if parts:(out/(name+'.bytes')).write_bytes(gzip.compress(json.dumps(dict(parts=parts),separators=(',',':')).encode(),compresslevel=9,mtime=0))
 for i,n in TEXTURES.items():
  image=obj[i].read().image.convert('RGBA');image.thumbnail((512,512));image.save(out/(n+'.png'))
 (out/'catalog.json').write_text(json.dumps(dict(outfits=catalog),separators=(',',':')))
 (out.parent/'GeometrySHA256.txt').write_text(''.join(hashlib.sha256(f.read_bytes()).hexdigest()+'  '+f.name+'\n' for f in sorted(out.iterdir()) if f.is_file()))
if __name__=='__main__':main()
