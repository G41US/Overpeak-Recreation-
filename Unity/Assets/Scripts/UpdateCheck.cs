using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

// Looks for a newer APK among the project's GitHub releases and hands it to Android's download manager.
public sealed class UpdateCheck : MonoBehaviour
{
    const string Repo="G41US/Overpeak-Recreation-",Prefix="peak-android-v",Apk="PeakSandbox.apk";
    [Serializable] class Release { public string tag_name; public bool draft; public Asset[] assets; }
    [Serializable] class Asset { public string name; public int size; }
    [Serializable] class Releases { public Release[] items; }
    public bool Checking { get; private set; }
    public string Available { get; private set; }
    public int Bytes { get; private set; }
    public string Status { get; private set; }="Not checked yet";
    public event Action Changed;

    public IEnumerator Check()
    {
        if(Checking)yield break;Checking=true;Status="Checking";Changed?.Invoke();
        using(var web=UnityWebRequest.Get("https://api.github.com/repos/"+Repo+"/releases?per_page=30"))
        {
            web.timeout=15;web.SetRequestHeader("Accept","application/vnd.github+json");yield return web.SendWebRequest();
            Checking=false;
            if(web.result!=UnityWebRequest.Result.Success)Status="No connection";
            else try
            {
                var list=JsonUtility.FromJson<Releases>("{\"items\":"+web.downloadHandler.text+"}");if(!Version.TryParse(Application.version,out var best))best=new Version(0,0);
                Available=null;
                foreach(var r in list.items??Array.Empty<Release>())
                {
                    if(r.draft||r.tag_name==null||!r.tag_name.StartsWith(Prefix,StringComparison.Ordinal)||!Version.TryParse(r.tag_name.Substring(Prefix.Length),out var v)||v<=best)continue;
                    var apk=(r.assets??Array.Empty<Asset>()).FirstOrDefault(x=>x.name==Apk&&x.size>0);if(apk==null)continue;best=v;Available=v.ToString();Bytes=apk.size;
                }
                Status=Available==null?"Up to date":"New version found";
            }
            catch(Exception e){Debug.LogWarning("Update check: "+e.Message);Status="Check failed";}
        }
        Changed?.Invoke();
    }
    public void Download()
    {
        if(Available==null)return;string url="https://github.com/"+Repo+"/releases/download/"+Prefix+Available+"/"+Apk;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))using(var version=new AndroidJavaClass("android.os.Build$VERSION"))
            if(version.GetStatic<int>("SDK_INT")>=29)
            using(var service=activity.Call<AndroidJavaObject>("getSystemService","download"))using(var uris=new AndroidJavaClass("android.net.Uri"))using(var uri=uris.CallStatic<AndroidJavaObject>("parse",url))using(var request=new AndroidJavaObject("android.app.DownloadManager$Request",uri))
            {
                request.Call<AndroidJavaObject>("setTitle","Peak "+Available).Dispose();request.Call<AndroidJavaObject>("setMimeType","application/vnd.android.package-archive").Dispose();
                request.Call<AndroidJavaObject>("setNotificationVisibility",1).Dispose();request.Call<AndroidJavaObject>("setDestinationInExternalPublicDir","Download","Peak-"+Available+".apk").Dispose();
                service.Call<long>("enqueue",request);Status="Downloading. Open it from your notifications";Changed?.Invoke();return;
            }
        }
        catch(Exception e){Debug.LogWarning("Download manager: "+e.Message);}
#endif
        Application.OpenURL(url);Status="Opened in your browser";Changed?.Invoke();
    }
}
