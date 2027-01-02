#!/usr/bin/env python3
"""Decode original 0.72 paired social upper-body tracks using matching source avatar axes.
Only named user-provided visual animation assets. No audio, executable or video extraction.
Run with the data.unity3d path (inside the user-supplied APK), and optionally a single rig.
Output JSONL envelopes, each containing a compressed resource. CI needs only the committed samples.
"""
import base64,bisect,gzip,json,math,struct,sys
from pathlib import Path
import UnityPy
from recovered_pose_extras import MAP,retarget_frame

PAIRS=[("handshake",1737,1738),("highfive",1749,1750),("hug",1751,1752)]
NAMES=["Hero"]+[f"Male_{i:02d}" for i in range(1,6)]+[f"Female_{i:02d}" for i in range(1,6)]
BONES=[n for n in MAP if "Leg" not in n and "Foot" not in n and "Toe" not in n]
def quat(d):return [d[k] for k in "xyzw"]
def decode_clip(obj):
    data=obj.read_typetree();m=data["m_MuscleClip"];c=m["m_Clip"]["data"];s=c["m_StreamedClip"];d=c["m_DenseClip"]
    sc=s["curveCount"];dc=d["m_CurveCount"];rows=[[] for _ in range(sc)]
    assert s.get("discreteCurveCount",0)==0
    raw=struct.pack("<"+"I"*len(s["data"]),*s["data"]);at=0
    while at<len(raw):
        tm,n=struct.unpack_from("<fi",raw,at);at+=8
        assert 0<=n<=sc
        for _ in range(n):
            idx,a,b,c0,e=struct.unpack_from("<iffff",raw,at);at+=20
            assert 0<=idx<sc
            rows[idx].append((tm,a,b,c0,e))
    assert at==len(raw)
    times=[[k[0] for k in row] for row in rows]
    const=c["m_ConstantClip"]["data"];v=d["m_SampleArray"];indices=m["m_IndexArray"]
    rate=d["m_SampleRate"];count=d["m_FrameCount"]
    assert len(v)==count*dc
    duration=float(m["m_StopTime"]-m["m_StartTime"])
    sample_count=max(2,round(duration*10)+1);frames=[]
    for i in range(sample_count):
        t=m["m_StartTime"]+duration*i/(sample_count-1)
        f=min(max((t-d["m_BeginTime"])*rate,0),count-1);j=int(f);j2=min(j+1,count-1);w=f-j
        def val(idx):
            if idx<0:return 0.
            if idx<sc:
                n=max(0,bisect.bisect_right(times[idx],t)-1);tm,a,b,c0,e=rows[idx][n]
                dt=0 if tm<-1e20 else max(0,t-tm)
                return ((a*dt+b)*dt+c0)*dt+e
            if idx<sc+dc:
                k=idx-sc
                return (1-w)*v[j*dc+k]+w*v[j2*dc+k]
            return const[idx-sc-dc]
        values=[float(val(indices[k])) for k in range(42,137)]+[0,0,0,1]
        assert all(math.isfinite(x) and abs(x)<5 for x in values)
        frames.append(values)
    return duration,frames

def main():
    env=UnityPy.load(sys.argv[1]);wanted=sys.argv[2:] or NAMES
    clips={o.path_id:decode_clip(o) for o in env.objects if o.assets_file.name=="resources.assets" and o.type.name=="AnimationClip" and o.path_id in {i for _,a,b in PAIRS for i in (a,b)}}
    assert len(clips)==6
    for o in env.objects:
        if o.type.name!="Avatar":continue
        d=o.read_typetree();name=d["m_Name"].removesuffix("Avatar")
        if name=="MC_Rig_Redesign":name="Hero"
        if name not in wanted:continue
        h=d["m_Avatar"]["m_Human"]["data"];s=h["m_Skeleton"]["data"];tos=dict(d["m_TOS"]);axes={}
        for id,n in zip(s["m_ID"],s["m_Node"]):
            if n["m_AxesId"]<0:continue
            a=s["m_AxesArray"][n["m_AxesId"]];x=tos[id].split(":")[-1]
            axes[x]=dict(pre=quat(a["m_PreQ"]),post=quat(a["m_PostQ"]),minimum=[a["m_Limit"]["m_Min"][k] for k in "xyz"],maximum=[a["m_Limit"]["m_Max"][k] for k in "xyz"],sign=[a["m_Sgn"][k] for k in "xyz"])
        assert len(axes)==(52 if name=="Hero" else 22),(name,len(axes))
        bones=[b for b in BONES if b in axes];assert all(b in bones for b in ("RightArm","RightForeArm","RightHand","LeftArm","LeftForeArm","LeftHand","Spine","Head"))
        model={"rig":[{"name":b,"r":[0,0,0,1]} for b in bones]};tracks=[]
        for label,a,b in PAIRS:
            id=a if name=="Hero" else b;duration,frames=clips[id];raw=bytearray();prev=None
            for frame in frames:
                values=retarget_frame(model,axes,frame)[:-4];assert len(values)==4*len(bones)
                for j in range(0,len(values),4):
                    q=values[j:j+4];assert all(math.isfinite(x) for x in q) and abs(sum(x*x for x in q)-1)<.001
                    if prev and sum(x*y for x,y in zip(q,prev[j:j+4]))<0:q=[-x for x in q]
                    values[j:j+4]=q
                    raw.extend(struct.pack("<4h",*(round(x*32767) for x in q)))
                prev=values
            payload=base64.b64encode(gzip.compress(bytes(raw),mtime=0)).decode()
            tracks.append(dict(name=label,source=id,frames=len(frames),duration=duration,packed=payload))
        print(json.dumps(dict(name=name,bones=bones,tracks=tracks),separators=(",",":")))
if __name__=="__main__":main()
