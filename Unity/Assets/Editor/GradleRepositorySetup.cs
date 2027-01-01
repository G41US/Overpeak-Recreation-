#if UNITY_ANDROID
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

namespace OverPeak.EditorTools
{
    // Unity generates its Gradle project after C#/IL2CPP compilation.
    public sealed class GradleRepositorySetup : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 1000;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var root = Directory.Exists(Path.Combine(path, "launcher")) ? path : Directory.GetParent(path).FullName;
            if (!File.Exists(Path.Combine(root, "settings.gradle")))
                throw new System.Exception("Generated Gradle settings not found: "+root);
            const string mirror = "maven { url = uri('https://maven-central.storage-download.googleapis.com/maven2') }";
            foreach(var file in Directory.GetFiles(root,"*.gradle",SearchOption.AllDirectories))
            {
                var original=File.ReadAllText(file);
                if(original.Contains("maven-central.storage-download.googleapis.com")) continue;
                // Prefer the Central mirror before the plugin portal, which redirects dependencies to Central.
                var updated=Regex.Replace(original, @"(?m)^(\s*)repositories\s*\{", m=>m.Value+"\n"+m.Groups[1].Value+"    "+mirror);
                if(updated==original)continue;
                File.WriteAllText(file,updated);
                Debug.Log("Configured Maven Central mirror: "+file);
            }
        }
    }
}
#endif
