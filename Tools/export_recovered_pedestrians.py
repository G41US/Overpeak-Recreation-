"""Export 0.72 pedestrian rig geometry and matching textures from owner-supplied base APK.
No audio/video/assets outside selected pedestrian mesh/texture references are exported.
Usage: PYTHONPATH=... python Tools/export_recovered_pedestrians.py <apk> <output-folder>
"""
import sys, math, zipfile, json, re
from pathlib import Path
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
import numpy as np
from scipy.spatial.transform import Rotation as R

def matrix(m):
    return np.array([[getattr(m,f"e{i}{j}") for j in range(4)] for i in range(4)], dtype=float)

def flat(a):
    return np.round(np.asarray(a,dtype=float),7).ravel().tolist()

def main(apk,out):
    out.mkdir(parents=True,exist_ok=True)
    e=UnityPy.load(zipfile.ZipFile(apk).read('assets/bin/Data/data.unity3d'))
    models={};tex={}
    # Original mesh coordinates are Z-up. The original LOD renderer uses -90° X.
    C=np.array([[1,0,0,0],[0,0,1,0],[0,-1,0,0],[0,0,0,1]],float)
    for o in e.objects:
        if o.type.name=='Texture2D':
            v=o.read()
            if re.fullmatch(r'(Male_0[1-6]|Female_0[1-5]|Thug_01)',v.m_Name):
                tex[v.m_Name]=v
        elif o.type.name=='SkinnedMeshRenderer':
            v=o.read()
            try:m=v.m_Mesh.deref_parse_as_object()
            except:continue
            match=re.fullmatch(r'(Male_0[1-6]|Female_0[1-5]|Thug1)_LOD([01])',m.m_Name,re.I)
            if not match:continue
            name=match[1] if match[1]!='Thug1' else 'Thug_01';lod=int(match[2])
            if lod in models.get(name,{}): continue
            bones=[p.deref_parse_as_object() for p in v.m_Bones]
            assert len(bones)==25 and len(m.m_BindPose)==25, m.m_Name
            ids={b.object_reader.path_id:i for i,b in enumerate(bones)}
            B=np.stack([matrix(b)@C.T for b in m.m_BindPose]); G=np.linalg.inv(B)
            rig=[]
            for i,b in enumerate(bones):
                parent=ids.get(b.m_Father.m_PathID,-1)
                assert parent<i,(name,parent,i)
                local=G[i] if parent<0 else np.linalg.solve(G[parent],G[i])
                scale=np.linalg.norm(local[:3,:3],axis=0)
                rot=local[:3,:3]/scale
                assert np.allclose(rot.T@rot,np.eye(3),atol=.006),(name,i,rot)
                assert np.linalg.det(rot)>0
                rig.append(dict(name=b.m_GameObject.deref_parse_as_object().m_Name.split(':')[-1],parent=parent,p=flat(local[:3,3]),q=flat(R.from_matrix(rot).as_quat()),s=flat(scale)))
            for ch in m.m_VertexData.m_Channels:ch.dimension &= 15
            h=MeshHandler(m)
            try:h.process()
            except Exception as ex:print("skip mesh",m.m_Name,o.path_id,ex);continue
            pos=np.array(h.m_Vertices)@C[:3,:3].T;norm=np.array(h.m_Normals)@C[:3,:3].T
            # Native triangle buffer order; the proper rotation preserves winding.
            groups=h.get_triangles();indices=[int(i) for tri in groups for f in tri for i in f]
            if h.m_BoneIndices is None:continue
            if h.m_BoneWeights is None:
                if np.asarray(h.m_BoneIndices).shape!=(len(pos),1):continue
                h.m_BoneWeights=np.ones((len(pos),1))
            bcount=np.asarray(h.m_BoneIndices).shape[1]
            if bcount<4:
                h.m_BoneIndices=np.pad(np.asarray(h.m_BoneIndices),((0,0),(0,4-bcount)))
                h.m_BoneWeights=np.pad(np.asarray(h.m_BoneWeights),((0,0),(0,4-bcount)))
            w=np.asarray(h.m_BoneWeights,float);bi=np.asarray(h.m_BoneIndices,int)
            assert len(w)==len(pos)==len(norm)==len(h.m_UV0)==len(bi)
            assert w.shape[1]==4 and bi.shape[1]==4 and np.max(bi)<25 and np.min(bi)>=0
            assert np.all(np.abs(w.sum(axis=1)-1)<.003)
            assert max(indices)<len(pos) and min(indices)>=0
            data=dict(rig=rig,bind=flat(B),pos=flat(pos),norm=flat(norm),uv=flat(h.m_UV0),weights=flat(w),bones=bi.ravel().tolist(),tri=indices,source=m.m_Name,renderer=o.path_id)
            models.setdefault(name,{})[lod]=data
    assert len(models)==12,models.keys()
    index=[]
    for name,lods in sorted(models.items()):
        if name=="Thug_01":continue # no verified matching named diffuse texture
        assert 0 in lods,(name,lods.keys())
        image=tex[name].image
        image.save(out/(name+'.png'))
        # independent rig per LOD; exact mesh/bind data kept rather than guessed shared skin weights.
        (out/(name+'.json')).write_text(json.dumps(dict(name=name,lods=[lods[i] for i in sorted(lods)]),separators=(',',':')))
        index.append(name)
        print(name,[len(lods[i]['pos'])//3 for i in sorted(lods)], image.size)
    (out/'index.json').write_text(json.dumps(dict(names=index),separators=(',',':')))
if __name__=='__main__':main(Path(sys.argv[1]),Path(sys.argv[2]))
