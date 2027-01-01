using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

public static class RecoveredVehicles {
 [Serializable] class Pack { public Vehicle[] vehicles; }
 [Serializable] class Vehicle {public string name;public Part[] parts;}
 [Serializable] class Part {public string name;public float[] vertices,color;public int[] indices;}
 class Variant {public string name;public Mesh[] meshes;public Material[] mats;public Bounds bounds;}
 static List<Variant> variants;
 static T Save<T>(T asset,string name) where T:UnityEngine.Object {
  string path="Assets/CityGenerated/"+name+".asset";asset.name=name;
  var old=AssetDatabase.LoadAssetAtPath<T>(path);
  if(!old){AssetDatabase.CreateAsset(asset,path);return asset;}
  EditorUtility.CopySerialized(asset,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(asset);return old;
 }
 public static void Prepare(){
  variants=new List<Variant>();const string path="Assets/Editor/RecoveredData/VehiclePrefabs.bytes";if(!File.Exists(path))return;
  var pack=JsonUtility.FromJson<Pack>(File.ReadAllText(path));if(pack==null||pack.vehicles==null)return;
  Shader shader=GraphicsSettings.currentRenderPipeline?Shader.Find("Universal Render Pipeline/Lit"):Shader.Find("Standard");if(!shader)return;
  for(int i=0;i<pack.vehicles.Length;i++){
   var v=pack.vehicles[i];var variant=new Variant{name=v.name,meshes=new Mesh[v.parts.Length],mats=new Material[v.parts.Length]};
   for(int j=0;j<v.parts.Length;j++){
    var p=v.parts[j];var vertices=new Vector3[p.vertices.Length/3];for(int k=0;k<vertices.Length;k++)vertices[k]=new Vector3(p.vertices[k*3],p.vertices[k*3+1],p.vertices[k*3+2]);
    var mesh=new Mesh{indexFormat=IndexFormat.UInt32};mesh.vertices=vertices;mesh.triangles=p.indices;mesh.RecalculateNormals();mesh.RecalculateBounds();
    if(j==0)variant.bounds=mesh.bounds;else variant.bounds.Encapsulate(mesh.bounds);
    variant.meshes[j]=Save(mesh,"Vehicle_"+i+"_"+j);var color=p.color;var material=new Material(shader){color=new Color(color[0],color[1],color[2])};if(material.HasProperty("_Glossiness"))material.SetFloat("_Glossiness",j==0?.15f:.65f);variant.mats[j]=Save(material,"VehicleMat_"+i+"_"+j);
   }
   variants.Add(variant);
  }
 }
 public static bool Spawn(Transform parent,Vector3 pos,float yaw,int index){
  if(variants==null||variants.Count==0)return false;
  var v=variants[index%variants.Count];var go=new GameObject("Parked "+v.name);go.transform.SetParent(parent,false);go.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,yaw,0));
  for(int i=0;i<v.meshes.Length;i++){
   var child=new GameObject(i==0?"Original wheels":"Original body");child.transform.SetParent(go.transform,false);child.AddComponent<MeshFilter>().sharedMesh=v.meshes[i];child.AddComponent<MeshRenderer>().sharedMaterial=v.mats[i];
  }
  var col=go.AddComponent<BoxCollider>();col.center=v.bounds.center;col.size=v.bounds.size;return true;
 }
}
