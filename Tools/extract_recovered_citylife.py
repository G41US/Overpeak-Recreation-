#!/usr/bin/env python3
"""Extract owner-supplied 0.72 trailer geometry, bird meshes, diffuse and decoded VAT frames only."""
import argparse,base64,gzip,io,json,zipfile
from pathlib import Path
import numpy as np
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
from extract_recovered_vehicles import packmesh,colors

def main():
 p=argparse.ArgumentParser();p.add_argument('xapk',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
 with zipfile.ZipFile(a.xapk) as outer:
  with zipfile.ZipFile(io.BytesIO(outer.read('com.rusergames.overpeak.apk'))) as apk:e=UnityPy.load(apk.read('assets/bin/Data/data.unity3d'))
 objs={(o.assets_file.name,o.path_id):o for o in e.objects}
 def mesh(i):return objs['sharedassets2.assets',i].read()
 def mrender(gid):return next(c.component.deref_parse_as_object() for c in objs['sharedassets2.assets',gid].read().m_Component if c.component.deref().type.name=='MeshRenderer')
 trailers=[]
 for name,id,gid,pos,tint in [('Woodlog',406,1330,[0,.866556,6.279997],[.40,.27,.14,1]),('Container',171,1209,[0,2.5,7.94],[.24,.35,.45,1]),('Container2',171,823,[0,2.5,7.94],[.65,.34,.16,1])]:
  q=np.array([-.5056400299072266,-.5056400299072266,-.4942956864833832]);w=.4942956864833832
  m=mesh(id);part=packmesh(m,name,id,[0,0,0],[0,0,0,1],[1]*3,colors(mrender(gid),False))
  v=np.array(part['positions']).reshape(-1,3)
  rot=lambda v:v+2*w*np.cross(q,v)+2*np.cross(q,np.cross(q,v))
  v=rot(v)+np.array(pos)
  # End at front hitch plane z=0; bottom at ground; retain original proportions.
  v[:,0]-=(v[:,0].min()+v[:,0].max())*.5;v[:,1]-=v[:,1].min();v[:,2]-=v[:,2].max()
  n=np.array(part['normals']).reshape(-1,3)
  part['positions']=v.round(5).ravel().tolist();part['normals']=rot(n).round(5).ravel().tolist()
  part['materials'][0]['color']=tint # stripped original shaders; representative paint
  trailers.append(dict(name=name,part=part,length=round(float(-v[:,2].min()),4),width=round(float(np.ptp(v[:,0])),4),height=round(float(v[:,1].max()),4)))
  print(name,'dimensions',trailers[-1]['length'],trailers[-1]['width'],trailers[-1]['height'],'vertices',len(v))
 birds=[]
 for name,mid,vat,tex,first in [('Crow',258,543,602,2),('Pigeon',358,544,615,3),('Seagull',229,538,675,2)]:
  m=mesh(mid);h=MeshHandler(m);h.process();v=np.array(h.m_Vertices);t=objs['resources.assets',vat].read();raw=np.frombuffer(t.image_data,np.uint8).reshape(t.m_Height,t.m_Width,3)
  assert t.m_Width==len(v) and t.m_TextureFormat==3
  uv2=np.array(h.m_UV1);assert np.allclose(uv2[:,0],np.arange(len(v))), 'VAT vertex indexing differs'
  # Fit affine position decode per channel to closest authored mesh pose; quantization residual checked.
  fits=[]
  for f in range(first,len(raw)):
   frame=raw[f]/255
   fit=np.array([np.polyfit(frame[:,k],v[:,k],1) for k in range(3)])
   residual=float(np.sqrt(np.mean((frame*fit[:,0]+fit[:,1]-v)**2)))
   fits.append((residual,f,fit))
  residual,f,fit=min(fits,key=lambda x:x[0]);assert residual<.01
  frames=raw[first:]/255*fit[:,0]+fit[:,1]
  # Last frame often duplicates first pose: keep all sampled VAT frames but remove exact duplicates at end.
  while len(frames)>2 and np.max(np.abs(frames[-1]-frames[-2]))<1e-6:frames=frames[:-1]
  png=io.BytesIO();objs['resources.assets',tex].read().image.save(png,format='PNG')
  part=packmesh(m,name,mid,[0,0,0],[0,0,0,1],[1]*3,[dict(name=name,color=[1,1,1,1],metallic=0,smoothness=.1)])
  birds.append(dict(name=name,part=part,frames=frames.round(5).ravel().tolist(),frameCount=len(frames),png=base64.b64encode(png.getvalue()).decode(),vatSource=vat,referenceFrame=f,fitResidual=round(residual,6)))
  print(name,len(v),'verts',len(frames),'VAT frames fit RMSE',residual,'bounds',frames.min((0,1)),frames.max((0,1)))
 pack=dict(version=1,trailers=trailers,birds=birds)
 a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_bytes(gzip.compress(json.dumps(pack,separators=(',',':'),allow_nan=False).encode(),mtime=0))
if __name__=='__main__':main()
