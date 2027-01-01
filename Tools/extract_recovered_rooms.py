#!/usr/bin/env python3
"""Recover only the user-provided original four intact / damaged room visual meshes.
The original Interior_Material has no bound textures; retain geometry, UVs,
normals and source IDs. Remove only the facade-facing wall for actual NYC access.
"""
import argparse,gzip,json,zipfile
from pathlib import Path
import UnityPy
from extract_recovered_vehicles import packmesh
SPECS=[(498,473),(515,351),(232,190),(365,472)]
COLLIDERS=[831,834,832,833]
def main():
 p=argparse.ArgumentParser();p.add_argument('apk',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
 with zipfile.ZipFile(a.apk) as z:e=UnityPy.load(z.read('assets/bin/Data/data.unity3d'))
 objs={(o.assets_file.name,o.path_id):o for o in e.objects}
 variants=[]
 for index,pair in enumerate(SPECS):
  room=[]
  for id in pair:
   m=objs['sharedassets2.assets',id].read()
   data=packmesh(m,m.m_Name,id,[0,0,0],[0,0,0,1],[1]*3,[])
   verts=data['positions']; z=max(verts[2::3])
   # Original +Z facade wall planes are removed (the streamed NYC wall already
   # supplies the outside surface + actual opening). Interior furniture stays.
   # Remove coplanar, broad front triangles only; leave detailed furniture.
   indices=[];removed=0
   for sub in data['submeshes']:
    src=sub['indices']
    for i in range(0,len(src),3):
     tri=src[i:i+3];points=[verts[v*3:v*3+3] for v in tri]
     dx=max(p[0] for p in points)-min(p[0] for p in points);dy=max(p[1] for p in points)-min(p[1] for p in points)
     if min(p[2] for p in points)>z-.35:
      removed+=1;continue
     indices+=tri
   room.append(dict(id=id,name=m.m_Name,positions=verts,normals=data['normals'],uv=data['uv'],tri=indices))
   print(m.m_Name,len(verts)//3,'vertices; front wall triangles removed',removed)
  # RoomCollision's own four box colliders, converted into room mesh local coordinates.
  go=objs['sharedassets2.assets',COLLIDERS[index]].read()
  tr=next(c.component.deref_parse_as_object() for c in go.m_Component if c.component.deref().type.name=='Transform')
  vec=lambda v:[float(v.x),float(v.y),float(v.z)]
  pos,scale=vec(tr.m_LocalPosition),vec(tr.m_LocalScale)
  boxes=[]
  for c in go.m_Component:
   o=c.component.deref()
   if o.type.name!='BoxCollider':continue
   box=o.read()
   boxes.append(dict(id=o.path_id,center=[p+s*q for p,s,q in zip(pos,scale,vec(box.m_Center))],size=[abs(s*q) for s,q in zip(scale,vec(box.m_Size))]))
  assert len(boxes)==4
  variants.append(dict(intact=room[0],damaged=room[1],depth=16 if index==1 else 8,boxes=boxes))
 a.output.parent.mkdir(parents=True,exist_ok=True)
 a.output.write_bytes(gzip.compress(json.dumps(dict(version=1,rooms=variants),separators=(',',':'),allow_nan=False).encode(),mtime=0))
 print('Recovered eight visual meshes',a.output.stat().st_size,'bytes')
if __name__=='__main__':main()
