#!/usr/bin/env python3
"""Extract visual geometry from an owner-supplied 0.72 base APK (UnityPy 1.26.3).
Only selected traffic and prop MeshFilters and render materials; no audio/video or original code.
"""
from pathlib import Path
import argparse,gzip,json,zipfile,math
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
VEHICLES={'Taxi':1634,'Jeep':1635,'Police':1636,'Van':1723,'Kooper':1119,'Panda':951,
          'FluxLine GT':1414,'Truck':1629,'Ponziac':1510,'Krish 300c':1649,'Truck2':1325}
PROPS={'Bench':[.31,.18,.09,1],'MailBox':[.19,.29,.39,1],'GasPump':[.5,.13,.08,1],'SingleCone':[.96,.37,.06,1]}
def vector(v):return [float(v.x),float(v.y),float(v.z)]
def packmesh(mesh,name,mesh_id,position,rotation,scale,materials):
    h=MeshHandler(mesh);h.process()
    vertices=[[round(float(x),6) for x in v] for v in h.m_Vertices]
    normals=[[round(float(x),6) for x in v[:3]] for v in h.m_Normals] if h.m_Normals else []
    uv=[[round(float(x),6) for x in v] for v in h.m_UV0] if h.m_UV0 else []
    tris=[[int(i) for f in t for i in f] for t in h.get_triangles()]
    assert len(vertices)>0 and all(len(t)>0 and max(t)<len(vertices) and min(t)>=0 and len(t)%3==0 for t in tris)
    assert all(math.isfinite(x) for p in vertices for x in p)
    return dict(name=name,source=mesh.object_reader.assets_file.name+':'+str(mesh_id),
                positions=[x for v in vertices for x in v],normals=[x for v in normals for x in v],
                uv=[x for v in uv for x in v],submeshes=[{'indices':t} for t in tris],
                position=position,rotation=rotation,scale=scale,materials=materials)
def colors(renderer,wheel):
    out=[]
    for pp in renderer.m_Materials:
        try:
            m=pp.deref_parse_as_object()
            cs=dict(m.m_SavedProperties.m_Colors); fl=dict(m.m_SavedProperties.m_Floats)
            c=cs.get('_BodyColor') or cs.get('_Color'); c=[c.r,c.g,c.b,1] if c else [.5,.5,.5,1]
            if wheel:c=[.045,.045,.055,1]
            out.append(dict(name=m.m_Name,color=c,metallic=.12 if wheel else .28,smoothness=.25 if wheel else .65))
        except Exception:out.append(dict(name='Neutral',color=[.5,.5,.5,1],metallic=0,smoothness=.2))
    return out
def main():
    p=argparse.ArgumentParser();p.add_argument('apk',type=Path);p.add_argument('output',type=Path);args=p.parse_args()
    with zipfile.ZipFile(args.apk) as z:env=UnityPy.load(z.read('assets/bin/Data/data.unity3d'))
    objs={(o.assets_file.name,o.path_id):o for o in env.objects}
    allvehicles=[]
    for name,id in VEHICLES.items():
        g=objs['sharedassets2.assets',id].read()
        t=next(c.component.deref_parse_as_object() for c in g.m_Component if c.component.deref().type.name=='Transform')
        parts=[];lod=[]
        for ch in t.m_Children:
            tr=ch.deref_parse_as_object();go=tr.m_GameObject.deref_parse_as_object()
            if go.m_Name=='HeadLight' or go.m_Name=='All_Wheels':continue
            f=next((c.component.deref_parse_as_object() for c in go.m_Component if c.component.deref().type.name=='MeshFilter'),None)
            r=next((c.component.deref_parse_as_object() for c in go.m_Component if c.component.deref().type.name=='MeshRenderer'),None)
            if f is None or r is None:continue
            mesh=f.m_Mesh.deref_parse_as_object()
            q=tr.m_LocalRotation
            part=packmesh(mesh,go.m_Name,mesh.object_reader.path_id,vector(tr.m_LocalPosition),[q.x,q.y,q.z,q.w],vector(tr.m_LocalScale),colors(r,'Wheel' in go.m_Name))
            if 'LOD' in go.m_Name.upper():lod.append(part)
            else:parts.append(part)
        assert len(parts)==4 and len(lod)==1 and {p['name'] for p in parts}>={'FL_Wheel','FR_Wheel','Rear_Wheels'}
        # Only one active LOD at runtime; body/wheels original hierarchy retained.
        allvehicles.append(dict(name=name,parts=parts,lod=lod,root=id))
    # Emit only selected original street props; no global scene duplication.
    props=[]
    for name in PROPS:
        candidates=[o for o in env.objects if o.type.name=='Mesh' and o.assets_file.name=='sharedassets2.assets' and o.read().m_Name==name]
        if candidates:
            o=candidates[0];m=o.read();props.append(dict(name=name,parts=[packmesh(m,name,o.path_id,[0,0,0],[0,0,0,1],[1,1,1],[dict(name=name,color=PROPS[name],metallic=.05,smoothness=.2)])],lod=[],root=0))
    pack=dict(version=1,vehicles=allvehicles,props=props)
    args.output.parent.mkdir(parents=True,exist_ok=True);args.output.write_bytes(gzip.compress(json.dumps(pack,separators=(',',':'),allow_nan=False).encode(),mtime=0))
    for v in allvehicles:print(v['name'],sum(len(p['positions'])//3 for p in v['parts']), 'vertices;',sum(sum(len(s['indices'])//3 for s in p['submeshes']) for p in v['parts']),'triangles')
    print('props:',[p['name'] for p in props], 'gzip',args.output.stat().st_size)
if __name__=='__main__':main()
