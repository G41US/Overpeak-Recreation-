using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private const string UpdateRepo="G41US/Overpeak-Recreation-";
        private const string TagPrefix="peak-android-v";
        private const string ReleaseBase="https://github.com/"+UpdateRepo+"/releases/download/";
        [Serializable] private class PreviewRelease { public string tag_name; public bool draft; public PreviewAsset[] assets; }
        [Serializable] private class PreviewAsset { public string name; public int size; }
        [Serializable] private class ReleaseList { public PreviewRelease[] items; }
        private bool checkingUpdates,updateMenuOpen;
        private string availableTag,updateStatus="Checking for updates…";
        private int availableBytes;
        private RectTransform updateBanner;
        private void OpenUpdateMenu()
        {
            if(gameMenu!=null)Destroy(gameMenu.gameObject);
            gameMenu=null;paused=true;ResetTouch();ascend=descend=sprint=false;
            updateMenuOpen=true;DrawUpdateMenu();
            if(!checkingUpdates)StartCoroutine(CheckPreviewUpdate(true));
        }
        private void DrawUpdateMenu()
        {
            if(!updateMenuOpen||!paused)return;
            if(gameMenu!=null)Destroy(gameMenu.gameObject);
            MakeMenu("ANDROID UPDATES");
            MenuChoice("INSTALLED   "+Application.version,132,()=>{});
            MenuChoice(updateStatus,56,()=>{});
            if(!string.IsNullOrEmpty(availableTag))
                MenuChoice("DOWNLOAD APK   "+(availableBytes/1000000f).ToString("0")+" MB",-20,BeginPreviewDownload);
            MenuChoice("CHECK AGAIN",-96,()=>{if(!checkingUpdates)StartCoroutine(CheckPreviewUpdate(true));});
            MenuChoice("BACK",-162,()=>{updateMenuOpen=false;CloseGameMenu();});
        }
        private IEnumerator CheckPreviewUpdate(bool manual)
        {
            if(checkingUpdates)yield break;checkingUpdates=true;
            updateStatus="Checking for updates…";if(manual)DrawUpdateMenu();
            using(var request=UnityWebRequest.Get("https://api.github.com/repos/"+UpdateRepo+"/releases?per_page=30"))
            {
                request.timeout=15;request.SetRequestHeader("Accept","application/vnd.github+json");
                yield return request.SendWebRequest();
                if(request.result!=UnityWebRequest.Result.Success){updateStatus="Check failed — retry";checkingUpdates=false;if(updateMenuOpen)DrawUpdateMenu();yield break;}
                try
                {
                    var list=JsonUtility.FromJson<ReleaseList>("{\"items\":"+request.downloadHandler.text+"}");
                    Version installed;if(!Version.TryParse(Application.version,out installed))installed=new Version(0,0);
                    Version highest=installed;availableTag=null;availableBytes=0;
                    foreach(var release in list.items??Array.Empty<PreviewRelease>())
                    {
                        if(release.draft||release.tag_name==null||!release.tag_name.StartsWith(TagPrefix,StringComparison.Ordinal))continue;
                        Version v;if(!Version.TryParse(release.tag_name.Substring(TagPrefix.Length),out v)||v<=highest)continue;
                        var apk=(release.assets??Array.Empty<PreviewAsset>()).FirstOrDefault(x=>x.name=="PeakSandbox.apk"&&x.size>0);
                        if(apk==null)continue;
                        highest=v;availableTag=TagPrefix+v.ToString();availableBytes=apk.size;
                    }
                    updateStatus=availableTag==null?"YOU ARE UP TO DATE":"NEW VERSION   "+highest;
                    if(availableTag!=null&&updateBanner==null&&canvas!=null)
                    {
                        updateBanner=Panel("Update available",new Vector2(.5f,0),new Vector2(320,52),new Vector2(0,67),new Color(.12f,.32f,.52f,.95f));
                        Label(updateBanner,"UPDATE AVAILABLE",20);updateBanner.gameObject.AddComponent<Button>().onClick.AddListener(OpenUpdateMenu);
                    }
                }
                catch(Exception ex){Debug.LogWarning("Update check: "+ex.Message);updateStatus="Check failed — retry";}
            }
            checkingUpdates=false;if(updateMenuOpen)DrawUpdateMenu();
        }
        private void BeginPreviewDownload()
        {
            if(string.IsNullOrEmpty(availableTag))return;
            string url=ReleaseBase+availableTag+"/PeakSandbox.apk";
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using(var version=new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    if(version.GetStatic<int>("SDK_INT")>=29)
                    {
                        using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                        using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
                        using(var service=activity.Call<AndroidJavaObject>("getSystemService","download"))
                        using(var uriClass=new AndroidJavaClass("android.net.Uri"))
                        using(var uri=uriClass.CallStatic<AndroidJavaObject>("parse",url))
                        using(var req=new AndroidJavaObject("android.app.DownloadManager$Request",uri))
                        {
                            req.Call<AndroidJavaObject>("setTitle","Peak Sandbox "+availableTag.Substring(TagPrefix.Length)).Dispose();
                            req.Call<AndroidJavaObject>("setDescription","Android update — open from Downloads when complete").Dispose();
                            req.Call<AndroidJavaObject>("setMimeType","application/vnd.android.package-archive").Dispose();
                            req.Call<AndroidJavaObject>("setNotificationVisibility",1).Dispose();
                            req.Call<AndroidJavaObject>("setDestinationInExternalPublicDir","Download","PeakSandbox-"+availableTag.Substring(TagPrefix.Length)+".apk").Dispose();
                            long id=service.Call<long>("enqueue",req);
                            PlayerPrefs.SetString("PeakDownloadId",id.ToString());
                            updateStatus="QUEUED — CHECK DOWNLOADS";DrawUpdateMenu();return;
                        }
                    }
                }
            }
            catch(Exception ex){Debug.LogWarning("DownloadManager fallback: "+ex.Message);}
#endif
            Application.OpenURL(url);updateStatus="OPENED IN BROWSER";DrawUpdateMenu();
        }
    }
}
