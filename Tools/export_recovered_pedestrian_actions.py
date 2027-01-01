"""Original NPC action samples and handheld visual assets from owner-supplied 0.72 XAPK.
Only local user-provided game data is read; no audio, executable or video payloads copied.
Uses the existing verified checkpoint's 99-value pose samples and original matched NPC Avatar axes.
"""
import io,sys,math,json,zipfile,hashlib
from pathlib import Path
import UnityPy,numpy as np
from scipy.spatial.transform import Rotation
from UnityPy.helpers.MeshHelper import MeshHandler
from recovered_pose_extras import retarget_frame,MAP

def q(a):return [a[k] for k in 'xyzw']
ACTIONS={"photo":1823,"cheer1":1778,"cheer2":1779,"cheer3":1780,"boo1":1775,"boo2":1776,"boo3":1777,
 "stumble":1832,"panic_stumble":1827,"carry":1783,"hold":1784,
 "bump_h_back":1844,"bump_h_front":1845,"bump_h_left":1846,"bump_h_right":1847,
 "bump_s_back":1848,"bump_s_front":1849,"bump_s_left":1850,"bump_s_right":1851,
 "fall":1835,"stand":1843,"jetski":1854,"speedboat":1855,"sportboat":1856,"swim":1853}
PROPS=[("Phone",5979,838,[.06,.065,.07,1]),("Apple",4378,922,[.72,.07,.035,1]),("Briefcase",4377,894,[.22,.12,.055,1]),("CoffeeCup",7905,1104,[.88,.83,.71,1]),("Brick",4379,1040,[.56,.22,.13,1])]
def flat(a):return np.round(np.asarray(a,dtype=float),6).ravel().tolist()
def get_pose(clip):
    """Constant/dense decode. Passenger clips 1854–56 are constant poses; reject streamed curves."""
    m=clip['m_MuscleClip'];c=m['m_Clip']['data'];s=c['m_StreamedClip'];d=c['m_DenseClip'];idx=m['m_IndexArray']
    assert s['curveCount']==0
    dense=list(d['m_SampleArray'][:d['m_CurveCount']]);vals=dense+list(c['m_ConstantClip']['data'])
    values=[float(vals[idx[i]]) if idx[i]>=0 and idx[i]<len(vals) else 0 for i in range(42,137)]
    root=[float(vals[idx[i]]) if idx[i]>=0 and idx[i]<len(vals) else 0 for i in range(10,14)]
    if np.linalg.norm(root)<.01:root=[0,0,0,1]
    return values+root
def main(xapk,models,checkpoint,out,propsout):
    z=zipfile.ZipFile(xapk)
    e=UnityPy.load(zipfile.ZipFile(io.BytesIO(z.read('com.rusergames.overpeak.apk'))).read('assets/bin/Data/data.unity3d'))
    objs={(o.assets_file.name,o.path_id):o for o in e.objects}
    ck=zipfile.ZipFile(io.BytesIO(checkpoint))
    refs={}
    for name,id in ACTIONS.items():
        if id in (1854,1855,1856):
            d=get_pose(objs['resources.assets',id].read_typetree())
            refs[name]=dict(rate=24,frames=2,values=d+d)
        else:refs[name]=json.loads(ck.read(f'Project/Assets/Resources/Motions/{id}.json'))
    # Verify the dense/constant index mapping on the two checkpoint upper-body static blends.
    for name in ('carry','hold'):
        id=ACTIONS[name];direct=get_pose(objs['resources.assets',id].read_typetree())
        ref=refs[name]['values'][:95]
        assert max(abs(a-b) for a,b in zip(direct[:95],ref))<1.1e-5
    # Verify original two photo events, not a fabricated timing.
    events=objs['resources.assets',1823].read_typetree()['m_Events']
    times=[a['time'] for a in events if a['functionName']=='OnlyPed_Photo']
    assert len(times)==2 and abs(times[0]-4.2083333)<1e-5 and abs(times[1]-5.9583333)<1e-5
    names=json.loads((models/'index.json').read_text())['names'];done=set();out.mkdir(parents=True,exist_ok=True)
    for o in e.objects:
        if o.type.name!='Avatar':continue
        d=o.read_typetree();name=d['m_Name'].removesuffix('Avatar')
        if name not in names or name=='Male_06':continue
        h=d['m_Avatar']['m_Human']['data'];s=h['m_Skeleton']['data'];t=dict(d['m_TOS']);axes={}
        for id,n in zip(s['m_ID'],s['m_Node']):
            if n['m_AxesId']<0:continue
            a=s['m_AxesArray'][n['m_AxesId']];x=t[id].split(':')[-1]
            axes[x]=dict(pre=q(a['m_PreQ']),post=q(a['m_PostQ']),minimum=[a['m_Limit']['m_Min'][c] for c in 'xyz'],maximum=[a['m_Limit']['m_Max'][c] for c in 'xyz'],sign=[a['m_Sgn'][c] for c in 'xyz'])
        lods=json.loads((models/(name+'.json')).read_text())['lods'];rig=lods[0]['rig'];assert [b['name'] for b in rig]==[b['name'] for b in lods[1]['rig']]
        assert len(axes)==22 and set(MAP)&set(axes)==set(MAP)&{b['name'] for b in rig}
        model={'rig':[dict(b,r=b['q']) for b in rig]};tracks=[]
        def forward(qs):
            g=[]
            for j,b in enumerate(rig):
                a=np.eye(4);a[:3,:3]=Rotation.from_quat(qs[j*4:j*4+4]).as_matrix()*np.array(b['s']);a[:3,3]=b['p'];g.append(a if b['parent']<0 else g[b['parent']]@a)
            return {b['name']:g[j][:3,3] for j,b in enumerate(rig)}
        for k,id in ACTIONS.items():
            clip=refs[k];duration=max(.08,(clip['frames']-1)/clip['rate'])
            count=max(2,round(duration*12)+1);samples=[]
            # Fall/stand/bumps are sampled poses only; actual root/rigid-body physics is project code.
            for i in range(count):
                f=round(i*(clip['frames']-1)/(count-1));qs=retarget_frame(model,axes,clip['values'][f*99:(f+1)*99])[:100]
                assert np.all(np.isfinite(qs)) and all(abs(sum(v*v for v in qs[j:j+4])-1)<.0001 for j in range(0,100,4))
                positions=forward(qs);hip=positions['Hips'];head=positions['Head']
                assert .2<np.linalg.norm(head-hip)<1.6
                for p in positions.values():assert np.linalg.norm(p-hip)<2.2
                samples+=qs
            tracks.append(dict(name=k,source=id,frames=count,duration=duration,rotations=[round(x,6) for x in samples]))
        (out/(name+'Actions.json')).write_text(json.dumps(dict(tracks=tracks),separators=(',',':')))
        done.add(name);print(name,'validated action samples',len(tracks),sum(x['frames'] for x in tracks))
    assert set(names)-{'Male_06'}==done
    rows=[]
    for name,root,mid,color in PROPS:
        go=objs['resources.assets',root].read();t=next(c.component.deref_parse_as_object() for c in go.m_Component if c.component.deref().type.name=='Transform');m=next(c.component.deref_parse_as_object().m_Mesh.deref_parse_as_object() for c in go.m_Component if c.component.deref().type.name=='MeshFilter')
        assert m.object_reader.path_id==mid
        h=MeshHandler(m);h.process();p=np.asarray(h.m_Vertices,float);n=np.asarray(h.m_Normals,float)[:,:3]
        assert p.shape==n.shape
        tri=[int(i) for part in h.get_triangles() for face in part for i in face];assert len(tri)%3==0 and min(tri)>=0 and max(tri)<len(p)
        # Preserve Unity-space geometry, source prefab hand transform and scale. Colors are project approximations.
        rows.append(dict(name=name,prefab=root,mesh=mid,pos=flat(p),norm=flat(n),tri=tri,color=color,
            position=[t.m_LocalPosition.x,t.m_LocalPosition.y,t.m_LocalPosition.z],rotation=[t.m_LocalRotation.x,t.m_LocalRotation.y,t.m_LocalRotation.z,t.m_LocalRotation.w],scale=[t.m_LocalScale.x,t.m_LocalScale.y,t.m_LocalScale.z]))
        print('original NPC prop',name,root,mid,len(p),'vertices')
    propsout.parent.mkdir(parents=True,exist_ok=True);propsout.write_text(json.dumps(dict(props=rows),separators=(',',':')))
if __name__=='__main__':
    xapk,models,pack,out,propsout=map(Path,sys.argv[1:])
    main(xapk,models,b''.join(p.read_bytes() for p in sorted(pack.glob('Unity-R5.zip.part-*'))),out,propsout)
