using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OverPeak.EditorTools
{
    public static class CityGraphicsAssets
    {
        // The sky is assigned at runtime; this reference prevents shader stripping.
        public static void Prepare()
        {
            const string folder="Assets/Resources/Kept",path=folder+"/PeakCitySky.mat";
            Directory.CreateDirectory(folder);AssetDatabase.Refresh();
            var shader=Shader.Find("Peak/CitySky");if(!shader)throw new InvalidOperationException("Peak/CitySky shader missing");
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat)AssetDatabase.CreateAsset(new Material(shader),path);
            else{mat.shader=shader;EditorUtility.SetDirty(mat);}
            AssetDatabase.SaveAssets();
        }
    }
}
