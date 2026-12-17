using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private bool cruisePose;
        private Vector3 heroRestPosition;
        private Quaternion heroRestRotation;
        private Transform heroCostumeCape;
        private readonly Color[] heroAccents={new Color(.16f,.85f,1),new Color(.66f,.54f,1),new Color(1,.48f,.12f),new Color(.53f,1,.55f)};
        private Material HeroArmor(Color c,float metallic,float smooth)
        {
            var m=Mat(c);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metallic);
            if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",smooth);
            return m;
        }
        private Material HeroGlow(Color color)
        {
            var m=HeroArmor(color,.15f,.45f);
            if(m.HasProperty("_EmissionColor")){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*1.4f);}
            return m;
        }
        private GameObject SuitPart(string label,PrimitiveType shape,Transform bone,Vector3 position,Vector3 size,Material mat,Quaternion rotation)
        {
            if(bone==null)return null;
            var obj=Shape(label,shape,position,size,mat,null,false);
            obj.transform.rotation=rotation;
            obj.transform.SetParent(bone,true);
            return obj;
        }
        private void BuildHeroCostume(Animator a)
        {
            heroCostumeCape=null;
            if(a.avatar==null||!a.avatar.isValid||!a.isHuman){Debug.LogWarning("Hero armor requires a humanoid rig");return;}
            Transform Bone(HumanBodyBones id)=>a.GetBoneTransform(id);
            var chest=Bone(HumanBodyBones.UpperChest)??Bone(HumanBodyBones.Chest)??Bone(HumanBodyBones.Spine);
            var hips=Bone(HumanBodyBones.Hips);
            var head=Bone(HumanBodyBones.Head);
            var left=Bone(HumanBodyBones.LeftUpperArm);var right=Bone(HumanBodyBones.RightUpperArm);
            if(chest==null||head==null||left==null||right==null)return;
            var rot=hero.rotation;
            var up=hero.up;var f=hero.forward;var side=hero.right;
            float width=Mathf.Clamp(Vector3.Distance(left.position,right.position),.32f,.57f);
            Vector3 center=(left.position+right.position)*.5f-up*.14f;
            var primary=HeroArmor(Color.Lerp(Suits[costume],Color.black,.20f),.35f,.56f);
            var dark=HeroArmor(new Color(.045f,.055f,.085f),.4f,.48f);
            var accent=HeroGlow(heroAccents[costume]);
            // Distinct original armor geometry, attached to animated joints in world scale.
            if(costume!=0)SuitPart("Hero chest shell",PrimitiveType.Sphere,chest,center+f*.095f,new Vector3(width*.94f,.30f,.19f),primary,rot);
            if(costume==0)BuildCapedHeroEmblem(chest,center+f*.15f,rot);else SuitPart("Chest center shield",PrimitiveType.Cube,chest,center+f*.225f,new Vector3(.17f,.13f,.025f),accent,rot*Quaternion.Euler(0,0,45));
            for(int sign=-1;sign<=1;sign+=2)
            {
                var shoulder=sign<0?left:right;
                var elbow=Bone(sign<0?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
                var hand=Bone(sign<0?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                var knee=Bone(sign<0?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                var foot=Bone(sign<0?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
                float bulk=costume==3?1.25f:costume==1?.86f:1f;
                if(costume!=0)SuitPart("Shoulder armor",PrimitiveType.Sphere,shoulder,shoulder.position+side*sign*.018f,new Vector3(.23f,.17f,.24f)*bulk,primary,rot);
                if(costume!=0&&elbow!=null&&hand!=null)
                {
                    var d=hand.position-elbow.position;
                    var qr=Quaternion.FromToRotation(Vector3.up,d.normalized);
                    var pos=Vector3.Lerp(elbow.position,hand.position,.60f);
                    SuitPart("Armored gauntlet",PrimitiveType.Capsule,elbow,pos,new Vector3(.14f,Mathf.Max(.07f,d.magnitude*.39f),.15f)*bulk,dark,qr);
                    SuitPart("Gauntlet energy cell",PrimitiveType.Sphere,elbow,pos+f*.065f,new Vector3(.09f,.13f,.055f),accent,rot);
                }
                if(knee!=null&&foot!=null&&costume!=0)
                {
                    var d=foot.position-knee.position;
                    SuitPart("Shin armor",PrimitiveType.Capsule,knee,Vector3.Lerp(knee.position,foot.position,.48f)+f*.035f,new Vector3(.16f,d.magnitude*.39f,.16f)*bulk,primary,Quaternion.FromToRotation(Vector3.up,d.normalized));
                }
            }
            if(hips!=null)
            {
                SuitPart("Utility belt",PrimitiveType.Cube,hips,hips.position+f*.11f,new Vector3(.30f,.065f,.08f),costume==0?HeroArmor(new Color(.83f,.54f,.075f),.25f,.35f):dark,rot);
                SuitPart("Belt emblem",PrimitiveType.Cube,hips,hips.position+f*.18f,new Vector3(.09f,.07f,.035f),accent,rot);
            }
            // Head bone is usually at the skull base; use a conservative face-relative visor.
            if(costume==1)
            {
                SuitPart("Night helmet",PrimitiveType.Sphere,head,head.position+up*.095f,new Vector3(.24f,.30f,.26f),dark,rot);
                SuitPart("Night visor",PrimitiveType.Cube,head,head.position+up*.11f+f*.125f,new Vector3(.19f,.045f,.035f),accent,rot);
            }
            else if(costume==2)
            {
                SuitPart("Hero mask",PrimitiveType.Sphere,head,head.position+up*.12f+f*.095f,new Vector3(.20f,.075f,.12f),dark,rot);
                SuitPart("Visor accent",PrimitiveType.Cube,head,head.position+up*.12f+f*.153f,new Vector3(.15f,.024f,.015f),accent,rot);
            }
            if(costume==0||costume==2)
            {
                var pivot=new GameObject("Hero cape attachment").transform;
                pivot.position=center+up*.12f-f*.14f;pivot.rotation=rot;pivot.SetParent(chest,true);
                var cloth=new GameObject("Hero cape",typeof(MeshFilter),typeof(MeshRenderer));cloth.transform.SetParent(pivot,false);
                // Model bones may be in centimeters; establish a world-sized cape before parenting.
                cloth.transform.SetParent(null,true);cloth.transform.position=pivot.position;cloth.transform.rotation=rot;cloth.transform.localScale=Vector3.one;cloth.transform.SetParent(pivot,true);
                var mesh=new Mesh{name="Original hero cape"};
                mesh.vertices=new[]{new Vector3(-width*.48f,0,0),new Vector3(0,0,-.02f),new Vector3(width*.48f,0,0),new Vector3(-width*.68f,-.55f,-.11f),new Vector3(0,-.6f,-.15f),new Vector3(width*.68f,-.55f,-.11f),new Vector3(-width*.84f,-1.30f,-.23f),new Vector3(0,-1.43f,-.27f),new Vector3(width*.84f,-1.30f,-.23f)};
                var tris=new List<int>{0,3,1,1,3,4,1,4,2,2,4,5,3,6,4,4,6,7,4,7,5,5,7,8};int count=tris.Count;for(int i=0;i<count;i+=3){tris.Add(tris[i]);tris.Add(tris[i+2]);tris.Add(tris[i+1]);}
                mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
                cloth.GetComponent<MeshFilter>().sharedMesh=mesh;cloth.GetComponent<MeshRenderer>().sharedMaterial=HeroArmor(costume==0?new Color(.65f,.035f,.045f):new Color(.48f,.055f,.045f),0,.25f);
                heroCostumeCape=pivot;
            }
            Debug.Log("Hero armor constructed for suit "+costume);
        }
        private void BuildCapedHeroEmblem(Transform parent,Vector3 position,Quaternion rotation)
        {
            // Original shield mesh and letter artwork for the private fan-style costume.
            var shield=new GameObject("Caped hero shield",typeof(MeshFilter),typeof(MeshRenderer));
            shield.transform.position=position;shield.transform.rotation=rotation;shield.transform.SetParent(parent,true);
            var mesh=new Mesh{name="Hero shield"};
            mesh.vertices=new[]{new Vector3(-.14f,.045f,0),new Vector3(-.075f,.105f,0),new Vector3(.075f,.105f,0),new Vector3(.14f,.045f,0),new Vector3(0,-.115f,0),Vector3.zero};
            mesh.uv=new[]{new Vector2(0,.7f),new Vector2(.23f,1),new Vector2(.77f,1),new Vector2(1,.7f),new Vector2(.5f,0),new Vector2(.5f,.5f)};
            mesh.triangles=new[]{0,1,5,1,2,5,2,3,5,3,4,5,4,0,5,5,1,0,5,2,1,5,3,2,5,4,3,5,0,4};
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            var texture=new Texture2D(128,128,TextureFormat.RGBA32,false);
            var red=new Color(.72f,.025f,.055f);var gold=new Color(1,.75f,.12f);
            for(int y=0;y<128;y++)for(int x=0;x<128;x++)
            {
                float u=x/127f,v=y/127f;
                bool letter=(v>.72f&&v<.87f&&u>.26f&&u<.76f)||(v>.49f&&v<.75f&&u>.24f&&u<.40f)||(v>.43f&&v<.58f&&u>.28f&&u<.72f)||(v>.23f&&v<.48f&&u>.60f&&u<.76f)||(v>.16f&&v<.30f&&u>.25f&&u<.73f);
                texture.SetPixel(x,y,letter?red:gold);
            }
            texture.Apply();var mat=HeroArmor(Color.white,.08f,.3f);mat.mainTexture=texture;
            shield.GetComponent<MeshFilter>().sharedMesh=mesh;shield.GetComponent<MeshRenderer>().sharedMaterial=mat;
        }
        private void UpdateHeroPresentation(float planar,bool boost)
        {
            if(importedHero==null)return;
            var target=heroRestPosition;
            if(flying&&!cruisePose)target.y+=.12f+Mathf.Sin(Time.time*2.6f)*.075f;
            importedHero.transform.localPosition=Vector3.Lerp(importedHero.transform.localPosition,target,Time.deltaTime*9);
            float lean=0;
            importedHero.transform.localRotation=Quaternion.Slerp(importedHero.transform.localRotation,heroRestRotation*Quaternion.Euler(lean,0,0),Time.deltaTime*9);
        }
    }
}
