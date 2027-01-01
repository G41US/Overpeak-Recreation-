"""Offline retarget of additional user-supplied 0.72 walk/punch clips.
Uses the same original axis mapping as the R6 reference; checks all 13 R6 first frames
before producing extra samples. No third-party dependencies.
"""
import math,json

def multiply(a,b):
    x,y,z,w=a;u,v,s,t=b
    return [w*u+x*t+y*s-z*v,w*v-x*s+y*t+z*u,w*s+x*v-y*u+z*t,w*t-x*u-y*v-z*s]
def normalized(q):
    n=math.sqrt(sum(v*v for v in q))
    return [v/n for v in q]
def conj(q): return [-q[0],-q[1],-q[2],q[3]]
def axisq(i,v):
    a=[0.,0.,0.,math.cos(v/2)];a[i]=math.sin(v/2);return a
def channel_map():
    m={}
    for i,n in enumerate(("Spine","Spine1","Spine2","Neck","Head")):m[n]=(3*i+2,3*i+1,3*i)
    for side,leg,arm,finger in (("Left",21,37,55),("Right",29,46,75)):
        m[side+"UpLeg"]=(leg+2,leg+1,leg)
        m[side+"Leg"]=(leg+4,None,leg+3)
        m[side+"Foot"]=(None,leg+6,leg+5)
        m[side+"ToeBase"]=(None,None,leg+7)
        m[side+"Shoulder"]=(None,arm+1,arm)
        m[side+"Arm"]=(arm+4,arm+3,arm+2)
        m[side+"ForeArm"]=(arm+6,None,arm+5)
        m[side+"Hand"]=(None,arm+8,arm+7)
        for i,digit in enumerate(("Thumb","Index","Middle","Ring","Pinky")):
            n=finger+4*i;m[side+"Hand"+digit+"1"]=(None,n+1,n)
            m[side+"Hand"+digit+"2"]=(None,None,n+2)
            m[side+"Hand"+digit+"3"]=(None,None,n+3)
    return m
MAP=channel_map()
def retarget_frame(model,axes,values):
    out=[]
    for bone in model["rig"]:
        name=bone["name"];channels=MAP.get(name.split(":")[-1]);axis=axes.get(name)
        if channels is None or axis is None:
            q=normalized(bone["r"])
        else:
            angles=[]
            for i,c in enumerate(channels):
                u=values[c] if c is not None else 0
                angles.append(((-u*axis["minimum"][i]) if u<0 else u*axis["maximum"][i])*axis["sign"][i])
            x,y,z=(axisq(i,v) for i,v in enumerate(angles))
            q=normalized(multiply(multiply(normalized(axis["pre"]),multiply(z,multiply(y,x))),conj(normalized(axis["post"]))))
        out += q
    return out+normalized(values[95:99])
def add_extra_tracks(z,model,tracks):
    source="Project/Assets/Resources/Motions/"
    axis_data=json.loads(z.read("Project/ReferenceAssets/AvatarAxes.json"))
    axes={b["name"]:b for b in axis_data["bones"]}
    def data(id): return json.loads(z.read(source+str(id)+".json"))
    max_error=0
    for clip in tracks.values():
        frame=retarget_frame(model,axes,data(clip["source"])["values"][:99])
        expected=clip["rotations"][:264]
        for i in range(0,264,4):
            a=normalized(expected[i:i+4]);b=normalized(frame[i:i+4])
            err=2*math.acos(min(1,abs(sum(x*y for x,y in zip(a,b)))))
            max_error=max(max_error,err)
    if max_error>.001:raise RuntimeError(f"Additional clip retarget diverged from R6: {max_error} radians")
    print(f"Retarget validation: 13 R6 first frames, max angular error {max_error:.8f} rad.")
    # The checkpoint keeps about 12 poses a second, which makes fast limbs jump; go back to the clips for 30.
    sources={k:t["source"] for k,t in tracks.items()};sources.update(walk=1888,punch=1918)
    for name,id in sources.items():
        d=data(id);frames=d["frames"];rate=d["rate"];n=max(2,round((frames-1)/rate*30)+1)
        samples=[]
        for i in range(n):
            at=i*(frames-1)/(n-1);j=min(int(at),frames-2);f=at-j
            a,b=(retarget_frame(model,axes,d["values"][k*99:(k+1)*99]) for k in (j,j+1))
            for q in range(0,264,4):
                s=1 if sum(a[q+c]*b[q+c] for c in range(4))>=0 else -1
                samples+=normalized([a[q+c]*(1-f)+b[q+c]*f*s for c in range(4)])
        tracks[name]={"source":id,"frames":n,"duration":(frames-1)/rate,"rotations":[round(v,5) for v in samples]}
    return tracks
