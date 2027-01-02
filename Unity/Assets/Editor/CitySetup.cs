using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OverPeak.EditorTools
{
    // Imports the New York textures and saves the finished materials the city loads at runtime. Run before every build.
    public static class CitySetup
    {
        private const string Art="Assets/Resources/NYC/facades/",Out="Assets/Resources/NYC/Materials/";
        private const int Columns=4,Rows=7,Slice=1024;

        [MenuItem("OverPeak/Prepare New York")]
        public static void Prepare()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            bool bottomFirst=SheetStartsAtBottom();
            var facade=Sheet("facade_albedo",true,Slice);var detail=Sheet("facade_detail",false,Slice/2);
            Texture2D asphalt=Flat("asphalt",true),asphaltN=Flat("asphalt_n",false,true),pavement=Flat("pavement",true),pavementN=Flat("pavement_n",false,true),grass=Flat("grass",true),grassN=Flat("grass_n",false,true);
            Texture2D bark=Flat("bark",true),barkN=Flat("bark_n",false,true),swell=Flat("water_n",false,true),grime=Flat("grime",false),leaves=Flat("leaves",true,false,true);

            Directory.CreateDirectory(Out);AssetDatabase.Refresh();
            Save("city","Peak/City",m=>{m.SetTexture("_Facade",facade);m.SetTexture("_Detail",detail);m.SetTexture("_Grime",grime);m.SetFloat("_RowFlip",bottomFirst?1:0);});
            void Ground(string name,Texture2D c,Texture2D n,float tile,Color tint,Action<Material> more=null)=>Save(name,"Peak/CityGround",m=>{m.SetTexture("_MainTex",c);m.SetTexture("_BumpMap",n);m.SetTexture("_Grime",grime);m.SetFloat("_Tile",tile);m.SetFloat("_StreetSurface",0);m.SetColor("_Color",tint);more?.Invoke(m);});
            Ground("ground",asphalt,asphaltN,8,Color.white,m=>{m.SetFloat("_Patches",1);m.SetFloat("_StreetSurface",1);});
            Ground("pavement",pavement,pavementN,6,new Color(.93f,.92f,.90f),m=>{m.SetFloat("_Mix",0);m.SetFloat("_StreetSurface",2);});
            Ground("grass",grass,grassN,4,Color.white);
            Ground("garden",grass,grassN,3,new Color(1f,.93f,.82f));
            Ground("land",asphalt,asphaltN,40,new Color(1.25f,1.2f,1.12f));
            Ground("trunk",bark,barkN,1,Color.white,m=>{m.SetFloat("_UseUV",1);m.SetFloat("_Vertex",1);m.SetFloat("_Mix",0);});
            Ground("markings",asphalt,asphaltN,8,Color.white,m=>{m.SetFloat("_Paint",1);m.SetFloat("_Mix",0);m.SetFloat("_Offset",-1);});
            Save("stradaTraffic","Peak/StradaTraffic",m=>{});
            Save("water","Peak/CityWater",m=>m.SetTexture("_BumpMap",swell));
            Save("leaves","Peak/CityLeaves",m=>m.SetTexture("_MainTex",leaves));
            Save("landmark","Peak/CityPlain",m=>m.SetTexture("_Grime",grime));
            Save("metal","Peak/CityPlain",m=>{m.SetTexture("_Grime",grime);m.SetFloat("_Metallic",.35f);});
            Save("lampGlow","Peak/CityPlain",m=>{m.SetTexture("_Grime",grime);m.SetVector("_Glow",new Vector4(.6f,5f,0,0));});
            AssetDatabase.SaveAssets();
            Debug.Log("New York materials ready (sheet rows from the "+(bottomFirst?"bottom":"top")+").");
        }

        // Rewrites the values in place so that references and GUIDs survive repeated runs.
        private static void Save(string name,string shaderName,Action<Material> fill)
        {
            var shader=Shader.Find(shaderName);if(shader==null)throw new Exception("City shader missing: "+shaderName);
            if(ShaderUtil.ShaderHasError(shader))throw new Exception("City shader does not compile: "+shaderName);
            string path=Out+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m==null){m=new Material(shader);AssetDatabase.CreateAsset(m,path);}
            m.shader=shader;m.enableInstancing=false;fill(m);EditorUtility.SetDirty(m);
        }

        private static TextureImporter Importer(string path)
            =>AssetImporter.GetAtPath(path) as TextureImporter??throw new Exception("City texture missing: "+path+" (run Tools/nyc/make_facades.py)");

        private static void Apply(TextureImporter i,int max,int quality)
        {
            i.npotScale=TextureImporterNPOTScale.None;i.mipmapEnabled=true;i.wrapMode=TextureWrapMode.Repeat;i.filterMode=FilterMode.Trilinear;i.maxTextureSize=max;
            var a=i.GetPlatformTextureSettings("Android");a.overridden=true;a.maxTextureSize=max;a.format=TextureImporterFormat.ASTC_6x6;a.compressionQuality=quality;i.SetPlatformTextureSettings(a);
            i.SaveAndReimport();
        }

        private static Texture2DArray Sheet(string name,bool color,int size)
        {
            string path=Art+name+".png";var i=Importer(path);
            i.textureType=TextureImporterType.Default;i.textureShape=TextureImporterShape.Texture2DArray;
            var s=new TextureImporterSettings();i.ReadTextureSettings(s);s.flipbookColumns=Columns;s.flipbookRows=Rows;s.sRGBTexture=color;s.alphaSource=TextureImporterAlphaSource.FromInput;s.alphaIsTransparency=false;i.SetTextureSettings(s);
            i.anisoLevel=6;Apply(i,8192,60);
            var t=AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);
            if(t==null||t.depth!=Columns*Rows||t.width!=size||t.height!=size)throw new Exception("City sheet imported wrongly: "+name+(t==null?" is no array":" "+t.width+"x"+t.height+"x"+t.depth));
            return t;
        }

        private static Texture2D Flat(string name,bool color,bool normal=false,bool cutout=false)
        {
            string path=Art+name+".png";var i=Importer(path);
            i.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;i.textureShape=TextureImporterShape.Texture2D;if(!normal)i.sRGBTexture=color;
            i.alphaSource=TextureImporterAlphaSource.FromInput;i.alphaIsTransparency=cutout;
            if(cutout){i.mipMapsPreserveCoverage=true;i.alphaTestReferenceValue=.4f;}
            i.anisoLevel=cutout?1:6;Apply(i,1024,80);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path)??throw new Exception("City texture did not import: "+name);
        }

        // Unity does not document whether slice 0 is the top or the bottom row of a sheet, so ask it with a tiny one.
        private static bool SheetStartsAtBottom()
        {
            const string path="Assets/CitySheetProbe.png";
            var t=new Texture2D(8,8,TextureFormat.RGBA32,false);var px=new Color32[64];
            for(int k=0;k<64;k++)px[k]=k>=32?new Color32(255,255,255,255):new Color32(0,0,0,255); // white = top row
            t.SetPixels32(px);File.WriteAllBytes(path,t.EncodeToPNG());UnityEngine.Object.DestroyImmediate(t);
            try
            {
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);var i=Importer(path);
                i.textureShape=TextureImporterShape.Texture2DArray;var s=new TextureImporterSettings();i.ReadTextureSettings(s);s.flipbookColumns=2;s.flipbookRows=2;s.readable=true;s.mipmapEnabled=false;i.SetTextureSettings(s);
                i.textureCompression=TextureImporterCompression.Uncompressed;
                var a=i.GetPlatformTextureSettings("Android");a.overridden=true;a.format=TextureImporterFormat.RGBA32;i.SetPlatformTextureSettings(a);i.SaveAndReimport();
                var array=AssetDatabase.LoadAssetAtPath<Texture2DArray>(path);if(array==null||array.depth!=4)throw new Exception("Texture array import is not working");
                int first=array.GetPixels32(0)[5].r,second=array.GetPixels32(1)[5].r;
                if(Math.Abs(first-second)>64)throw new Exception("Texture array slices run down the columns; PeakCity.shader expects rows");
                return first<128;
            }
            finally{AssetDatabase.DeleteAsset(path);}
        }
    }
}
