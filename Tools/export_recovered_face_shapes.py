#!/usr/bin/env python3
"""Export exact sparse source LOD0 facial blendshape deltas from user's original 0.72 visual asset.
Output JSONL. Coordinates match export_recovered_pedestrians.py (x,z,-y).
No audio/video/executable material is used.
"""
import UnityPy,base64,gzip,json,math,re,struct,sys
def main():
    env=UnityPy.load(sys.argv[1]);wanted=set(sys.argv[2:]);done=set()
    for o in env.objects:
        if o.type.name!="Mesh":continue
        a=o.read();n=a.m_Name
        if not re.fullmatch(r"(Male_0[1-6]|Female_0[1-5])_LOD0",n):continue
        name=n[:-5]
        if wanted and name not in wanted:continue
        assert name not in done
        s=a.m_Shapes;count=a.m_VertexData.m_VertexCount
        assert len(s.channels)==11 and len(s.shapes)==11 and len(s.fullWeights)==11
        out=[]
        for ch in s.channels:
            assert ch.frameCount==1
            frame=s.shapes[ch.frameIndex];weight=s.fullWeights[ch.frameIndex];assert weight==100 and frame.vertexCount>0
            raw=bytearray();seen=set();max_delta=0.
            for v in s.vertices[frame.firstVertex:frame.firstVertex+frame.vertexCount]:
                assert v.index not in seen and 0<=v.index<count;seen.add(v.index)
                vectors=(v.vertex,v.normal,v.tangent)
                coords=[x for q in vectors for x in (q.x,q.z,-q.y)]
                assert len(coords)==9 and all(math.isfinite(q) for q in coords)
                max_delta=max(max_delta,math.sqrt(sum(x*x for x in coords[:3])))
                raw.extend(struct.pack("<I9f",v.index,*coords))
            assert max_delta<.4,(name,ch.name,max_delta)
            out.append(dict(name=ch.name,count=frame.vertexCount,weight=weight,packed=base64.b64encode(gzip.compress(raw,mtime=0)).decode()))
        done.add(name);print(json.dumps(dict(name=name,sourceFile=o.assets_file.name,source=o.path_id,vertices=count,channels=out),separators=(",",":")))
    assert (not wanted and len(done)==11) or done==wanted,done
if __name__=="__main__":main()
