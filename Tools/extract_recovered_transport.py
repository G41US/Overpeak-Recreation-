#!/usr/bin/env python3
"""Visual-only original aircraft, watercraft and rail meshes from owner-supplied 0.72 APK."""
import argparse,gzip,json,zipfile
from pathlib import Path
import UnityPy
from extract_recovered_vehicles import packmesh,colors
# source flat geometry and transformed original scale; train downsized to NYC standard car.
# Boat wake points +Z and helicopter headlight -Z in original, reverse yaw so runtime +Z forward.
SPECS=[
 ('Train','sharedassets2.assets',152,1527,.28,False),
 ('Airliner','sharedassets2.assets',176,1482,35,False),
 ('Helicopter','resources.assets',1062,1259,100,True),
 ('SpeedBoat','sharedassets2.assets',254,1483,100,True),
 ('SportBoat','sharedassets2.assets',378,1823,100,True),
 ('JetSki','sharedassets2.assets',265,1898,100,True),
 ('Biplane','resources.assets',1023,933,100,False),
]
def main():
 p=argparse.ArgumentParser();p.add_argument('apk',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
 with zipfile.ZipFile(a.apk) as file:e=UnityPy.load(file.read('assets/bin/Data/data.unity3d'))
 objs={(o.assets_file.name,o.path_id):o for o in e.objects}
 models=[]
 for name,asset,id,goid,scale,reverse in SPECS:
  mesh=objs[asset,id].read()
  go=objs['sharedassets2.assets',goid].read();r=next(c.component.deref_parse_as_object() for c in go.m_Component if c.component.deref().type.name=='MeshRenderer')
  mat=colors(r,False)
  part=packmesh(mesh,name,id,[0,1.15,0] if name=='Train' else [0,0,0],[0,1,0,0] if reverse else [0,0,0,1],[scale]*3,mat)
  parts=[part]
  if name=='Helicopter':
   rotor=objs['resources.assets',803].read()
   parts.append(packmesh(rotor,'Main_Rotor',803,[0,4.826,0],[0,0,0,1],[100]*3,[dict(name='Rotor',color=[.08,.09,.11,1],metallic=.3,smoothness=.2)]))
  if name=='Biplane':
   rotor=objs['resources.assets',1061].read()
   parts.append(packmesh(rotor,'Propeller',1061,[0,3.203,3.181],[0,0,0,1],[100]*3,[dict(name='Propeller',color=[.13,.12,.10,1],metallic=.2,smoothness=.2)]))
  models.append(dict(name=name,parts=parts,lod=[],root=goid))
  print(name,sum(len(p['positions'])//3 for p in parts),'vertices', 'source',asset,id)
 # Include native rail bed mesh as reference, not used for the actual NYC bridge rail geometry.
 pack=dict(version=1,models=models)
 a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_bytes(gzip.compress(json.dumps(pack,separators=(',',':'),allow_nan=False).encode(),mtime=0))
if __name__=='__main__':main()
