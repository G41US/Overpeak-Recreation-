namespace OverPeak.World{using System;using System.Collections.Generic;using UnityEngine;
public sealed class CityPack{public static CityPack Load(byte[] d,string n)=>null;public int TileCount;}
public struct CityRoad{public Vector3[] points;public float width;public int roadClass;public bool oneWay,elevated;public string name;}
public sealed class CityMaterials{public Material city,ground,pavement,grass,garden,water,markings,trunk,leaves,metal,lampGlow,landmark,land;}
public sealed class CityStreamer:MonoBehaviour{public static CityStreamer Create(CityPack p,CityMaterials m,byte[] l,byte[] k)=>null;public int Quality{get;set;}public void Tick(Vector3 h,Vector3 c,Vector3 f,Vector3 v){}public void LoadNow(Vector3 p,Vector3 f){}public bool IsSolid(Vector3 p)=>true;
public event Action<Vector2Int,CityRoad[]> RoadsLoaded;public event Action<Vector2Int> RoadsUnloaded;public readonly List<Vector3> LampSpots=new List<Vector3>();public string StreetName(Vector3 p)=>"";public string Stats=>"";public void Clear(){}}}
