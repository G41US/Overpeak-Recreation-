using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Six original Strada STR1 lite models: licensed MIT (see Resources/StradaTraffic/LICENSE).
// The source packets are bundled unchanged. Decode once into one shared body+four-wheel mesh per car.
public sealed class StradaTrafficVisual
{
    static readonly Mesh[] meshes=new Mesh[6];
    static readonly string[] labels={"Verona Corsa 6S","Verona Falco R","Verona Strale 82","Viaggio Livia Turismo","Viaggio Rocca Q4","Viaggio Borgo Furgone"};
    static readonly Color32[] paints={new Color32(80,87,96,255),new Color32(168,26,18,255),new Color32(218,157,31,255),new Color32(16,80,64,255),new Color32(219,215,208,255),new Color32(25,29,35,255),new Color32(25,75,136,255),new Color32(106,31,38,255)};
    readonly Renderer renderer;readonly MaterialPropertyBlock block=new MaterialPropertyBlock();readonly bool parked;
    static Material material;
    float phase;bool lastBrake;
    public static int VariantCount {get{int count=0;for(int i=0;i<meshes.Length;i++)if(Get(i))count++;return count;}}
    public static string Label(int id)=>"Strada_"+labels[Mathf.Clamp(id,0,labels.Length-1)];
    public static GameObject Create(int id,Transform parent,int paint,bool parked,out StradaTrafficVisual visual)
    {
        visual=null;var mesh=Get(id);if(!mesh)return null;
        if(!material)material=Resources.Load<Material>("NYC/Materials/stradaTraffic");
        if(!material)return null;
        var go=new GameObject(Label(id));go.transform.SetParent(parent,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
        visual=new StradaTrafficVisual(renderer,paint,parked);return go;
    }
    StradaTrafficVisual(Renderer r,int paint,bool parked)
    {
        renderer=r;this.parked=parked;block.SetColor("_BodyPaint",paints[Mathf.Abs(paint)%paints.Length]);Apply(false);
    }
    void Apply(bool brake)
    {
        block.SetVector("_WheelSpin",new Vector4(Mathf.Cos(phase),Mathf.Sin(phase),0,0));
        block.SetVector("_RoadLights",new Vector4(parked?0:1,brake&&!parked?1:0,0,0));renderer.SetPropertyBlock(block);lastBrake=brake;
    }
    public void Move(float speed,float dt,bool brake)
    {
        if(!renderer||parked)return;
        if(speed>.05f){phase=Mathf.Repeat(phase+speed*dt/.35f,Mathf.PI*2);Apply(brake);}
        else if(brake!=lastBrake)Apply(brake);
    }
    sealed class Group
    {
        public Vector3[] pos,normal;public Color32[] color;public Vector2[] finish;public int[] indices;
    }
    static Color32 Finish(int m,int occ)
    {
        // RGB approximates the original finish palette; alpha carries roughness. Body paint
        // is a separate per-instance uniform so all colourways reuse the source geometry.
        int rgb;byte smooth;
        switch(m)
        {
            case 0:rgb=0xffffff;smooth=190;break;
            case 1:rgb=0x26333c;smooth=222;break;
            case 2:rgb=0x22262b;smooth=170;break;
            case 3:rgb=0x24272c;smooth=58;break;
            case 4:rgb=0x9ba1ab;smooth=166;break;
            case 5:rgb=0xc6c7c9;smooth=188;break;
            case 6:rgb=0x242426;smooth=28;break;
            case 7:rgb=0x891425;smooth=185;break;
            case 8:case 9:rgb=0xbb1728;smooth=180;break;
            case 10:rgb=0xc4d6ef;smooth=205;break;
            case 11:rgb=0xdedbd0;smooth=72;break;
            case 12:rgb=0x2855bd;smooth=65;break;
            case 13:rgb=0xe9b93c;smooth=139;break;
            case 14:rgb=0x31363e;smooth=145;break;
            case 15:rgb=0x59616d;smooth=180;break;
            case 16:rgb=0xcb4d24;smooth=120;break;
            case 17:rgb=0x85827d;smooth=160;break;
            case 18:rgb=0x383733;smooth=35;break;
            case 19:rgb=0x212327;smooth=35;break;
            case 20:rgb=0x998e7b;smooth=60;break;
            default:rgb=0x47494b;smooth=80;break;
        }
        float shade=Mathf.Lerp(.60f,1,Mathf.Clamp01(occ/255f));
        return new Color32((byte)(((rgb>>16)&255)*shade),(byte)(((rgb>>8)&255)*shade),(byte)((rgb&255)*shade),smooth);
    }
    static Group Read(BinaryReader r)
    {
        int n=r.ReadInt32(),ic=r.ReadInt32();
        if(n<=0||n>50000||ic<3||ic>250000||ic%3!=0||r.BaseStream.Position+(long)n*16+(long)ic*4>r.BaseStream.Length)throw new InvalidDataException("Invalid STR1 group");
        var g=new Group{pos=new Vector3[n],normal=new Vector3[n],color=new Color32[n],finish=new Vector2[n],indices=new int[ic]};
        for(int i=0;i<n;i++)
        {
            g.pos[i]=new Vector3(r.ReadInt16()/12000f,r.ReadInt16()/12000f,r.ReadInt16()/12000f);
            g.normal[i]=new Vector3(r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f).normalized;
            int finish=r.ReadInt16(),occ=r.ReadInt16();
            g.color[i]=Finish(finish,occ);g.finish[i]=new Vector2(finish==0?1:0,finish==10?1:finish==7||finish==8||finish==9?2:0);
        }
        for(int i=0;i<ic;i++){int index=r.ReadInt32();if(index<0||index>=n)throw new InvalidDataException("STR1 index out of range");g.indices[i]=index;}
        return g;
    }
    static Mesh Get(int id)
    {
        if(id<0||id>=meshes.Length)return null;if(meshes[id])return meshes[id];
        var file=Resources.Load<TextAsset>("StradaTraffic/Lite_"+id);
        if(!file)return null;
        try
        {
            using(var reader=new BinaryReader(new MemoryStream(file.bytes,false)))
            {
                if(reader.ReadUInt32()!=0x31525453)throw new InvalidDataException("STR1 magic");
                float offset=reader.ReadSingle(),radius=reader.ReadSingle(),frontRadius=reader.ReadSingle(),rear=reader.ReadSingle(),front=reader.ReadSingle(),tail=reader.ReadSingle();
                if(offset<=0||radius<=0||frontRadius<=0||front>=rear||tail<rear)throw new InvalidDataException("STR1 axle geometry");
                Group body=Read(reader),wheel=Read(reader);if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("STR1 trailing data");
                int count=body.pos.Length+wheel.pos.Length*4;
                var vertices=new List<Vector3>(count);var normals=new List<Vector3>(count);var colors=new List<Color32>(count);
                var finish=new List<Vector2>(count);var spins=new List<Vector4>(count);var triangles=new List<int>(body.indices.Length+wheel.indices.Length*4);
                // Source nose is -Z. Rotate the packet into the game's +Z-forward car basis.
                // This is a proper rotation, not a handedness reflection. Preserve index order:
                // source triangle cross products agree with the packed normals, like Peak meshes.
                Vector3 Convert(Vector3 p)=>new Vector3(-p.x,p.y,-p.z);
                void Append(Group group,Vector3 scale,Vector3 center,bool rolling)
                {
                    int start=vertices.Count;var convertedCenter=Convert(center);
                    for(int i=0;i<group.pos.Length;i++)
                    {
                        vertices.Add(Convert(Vector3.Scale(group.pos[i],scale)+center));
                        normals.Add(Convert(new Vector3(group.normal[i].x/scale.x,group.normal[i].y/scale.y,group.normal[i].z/scale.z)).normalized);
                        colors.Add(group.color[i]);finish.Add(group.finish[i]);
                        spins.Add(rolling?new Vector4(convertedCenter.x,convertedCenter.y,convertedCenter.z,1):Vector4.zero);
                    }
                    // Wheels are mirrored in two axes for one side exactly as in Strada: determinant remains positive.
                    foreach(int index in group.indices)triangles.Add(start+index);
                }
                Append(body,Vector3.one,Vector3.zero,false);
                foreach(float z in new[]{rear,front})foreach(int sign in new[]{-1,1})
                {
                    float r=z>0?radius:frontRadius,factor=r/radius;
                    Append(wheel,new Vector3(sign,factor,sign*factor),new Vector3(sign*offset,r,z),true);
                }
                var mesh=new Mesh{name=Label(id),indexFormat=count>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
                mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetUVs(0,finish);mesh.SetUVs(1,spins);mesh.SetTriangles(triangles,0,true);
                mesh.UploadMeshData(false);meshes[id]=mesh;return mesh;
            }
        }
        catch(Exception e){Debug.LogError("Peak: invalid Strada traffic packet "+id+" "+e.Message);return null;}
    }
    public static bool VerifyGeometry()
    {
        var names=new HashSet<string>();
        for(int i=0;i<meshes.Length;i++)
        {
            var mesh=Get(i);if(!mesh||mesh.vertexCount<5000||mesh.GetIndexCount(0)<20000||mesh.bounds.size.z<3.7f||mesh.bounds.size.z>5.2f||mesh.bounds.size.x<1.6f||mesh.bounds.size.y<1.1f||!names.Add(mesh.name))return false;
            var palette=new HashSet<Color32>(mesh.colors32);var spin=new List<Vector4>();mesh.GetUVs(1,spin);
            var wheels=new HashSet<Vector4>();foreach(var v in spin)if(v.w>.5f)wheels.Add(v);
            if(palette.Count<12||wheels.Count!=4)return false;
        }
        return Resources.Load<Material>("NYC/Materials/stradaTraffic")!=null;
    }
}
