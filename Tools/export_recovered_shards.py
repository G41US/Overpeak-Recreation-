"""Extract only eight original 0.72 building fracture fragment meshes from owner-supplied XAPK.
Normalized uniformly to a unit maximum extent for the bounded physics debris pool.
"""
import sys,io,zipfile,json,hashlib
from pathlib import Path
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
import numpy as np
def main(xapk,out):
 z=zipfile.ZipFile(xapk)
 e=UnityPy.load(zipfile.ZipFile(io.BytesIO(z.read('com.rusergames.overpeak.apk'))).read('assets/bin/Data/data.unity3d'))
 ids={179,215,335,360,389,501,509,514};rows=[]
 for o in e.objects:
  if o.type.name!='Mesh' or o.assets_file.name!='sharedassets2.assets' or o.path_id not in ids:continue
  m=o.read();assert m.m_Name.startswith('BuildingNine__1__fr_')
  h=MeshHandler(m);h.process();p=np.asarray(h.m_Vertices,float);n=np.asarray(h.m_Normals,float)
  assert p.ndim==2 and p.shape[1]>=3;p=p[:,:3];n=n[:,:3] if n.ndim==2 and len(n)==len(p) and n.shape[1]>=3 else np.zeros_like(p)
  # Same handedness as source; rotate Z-up into upright Y-up.
  p=p[:,[0,2,1]];p[:,2]*=-1;n=n[:,[0,2,1]];n[:,2]*=-1
  lo,hi=p.min(0),p.max(0);scale=float(max(hi-lo));assert scale>0
  p=(p-(lo+hi)*.5)/scale
  tri=[int(v) for group in h.get_triangles() for face in group for v in face]
  assert len(tri)%3==0 and min(tri)>=0 and max(tri)<len(p) and np.isfinite(p).all() and np.isfinite(n).all()
  rows.append(dict(name=m.m_Name,source=o.path_id,pos=np.round(p,6).ravel().tolist(),norm=np.round(n,6).ravel().tolist(),tri=tri))
 assert {r['source'] for r in rows}==ids
 out.parent.mkdir(parents=True,exist_ok=True);out.write_text(json.dumps(dict(shards=sorted(rows,key=lambda r:r['source'])),separators=(',',':')))
 print('PeakDestruction: 8 source fracture fragment shapes,',sum(len(r['pos'])//3 for r in rows),'vertices;',hashlib.sha256(out.read_bytes()).hexdigest())
if __name__=='__main__':main(Path(sys.argv[1]),Path(sys.argv[2]))
