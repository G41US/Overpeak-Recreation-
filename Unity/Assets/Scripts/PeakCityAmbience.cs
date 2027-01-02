using System;
using UnityEngine;

// Six additional original nonmusical city voices: four environmental loops and
// two short, positional, synthesized nonverbal reactions. No recordings, music,
// network assets or per-pedestrian AudioSource allocations.
public sealed class PeakCityAmbience : MonoBehaviour
{
    public enum Reaction { Alarm, Cheer, Disapproval }
    public struct SceneSample
    {
        public int traffic,people,reactionId;
        public Vector3 trafficPosition,peoplePosition,reactionPosition;
        public Reaction reaction;
    }
    public struct Mix
    {
        public float Street,Crowd,Park,Water,AltitudeWind;
    }
    enum Layer { Street,Crowd,Park,Water,Alarm,Cheer,Disapproval }
    const int Rate=16000,LoopCount=4,ReactionCount=2,LoopSeconds=4;
    readonly AudioSource[] loops=new AudioSource[LoopCount],reactionVoices=new AudioSource[ReactionCount];
    readonly AudioClip[] clips=new AudioClip[7];
    readonly float[] target=new float[LoopCount],reactionGain=new float[ReactionCount],voiceUntil=new float[ReactionCount];
    readonly Vector3[] anchor=new Vector3[LoopCount];
    readonly bool[] placed=new bool[LoopCount],started=new bool[LoopCount];
    readonly int[] cooldownIds=new int[12];
    readonly float[] cooldownEnds=new float[12];
    float nextMix,nextReaction;
    int cooldownCursor,reactionSerial;
    PeakPlayer hero;
    bool paused,initialised;
    public static PeakCityAmbience Instance{get;private set;}
    public int VoiceCap=>LoopCount+ReactionCount;
    public int ReactionEvents{get;private set;}
    public bool Paused=>paused;
    public bool ReactionReady=>!paused&&Time.time>=nextReaction&&(Time.time>=voiceUntil[0]||Time.time>=voiceUntil[1]);
    public SceneSample LastScene{get;private set;}
    public Mix LastMix{get;private set;}
    public int MixedVoices
    {
        get{int n=0;foreach(var s in loops)if(s&&s.volume>.002f)n++;foreach(var s in reactionVoices)if(s&&s.volume>.002f)n++;return n;}
    }
    public float MaxVolume
    {
        get{float n=0;foreach(var s in loops)if(s)n=Mathf.Max(n,s.volume);foreach(var s in reactionVoices)if(s)n=Mathf.Max(n,s.volume);return n;}
    }
    public float LoopVolume(int i)=>i>=0&&i<LoopCount&&loops[i]?loops[i].volume:0;
    public Vector3 LoopPosition(int i)=>i>=0&&i<LoopCount&&loops[i]?loops[i].transform.position:Vector3.zero;
    public Vector3 LastReactionPosition{get;private set;}

    public void Initialize(PeakPlayer player)
    {
        if(initialised)return;initialised=true;hero=player;Instance=this;
        for(int i=0;i<clips.Length;i++)clips[i]=Synthesize((Layer)i);
        for(int i=0;i<LoopCount;i++)loops[i]=Voice("City ambience "+(Layer)i,i==3?11:7,95,true);
        for(int i=0;i<ReactionCount;i++)reactionVoices[i]=Voice("Nearby civilian reaction "+i,1.5f,36,false);
        ResetCityAudio();
    }
    AudioSource Voice(string label,float min,float max,bool loop)
    {
        var go=new GameObject(label); // world space: never parent to the moving player
        var source=go.AddComponent<AudioSource>();
        source.playOnAwake=false;source.loop=loop;source.spatialBlend=1;
        source.rolloffMode=AudioRolloffMode.Linear;source.dopplerLevel=0;source.minDistance=min;source.maxDistance=max;
        source.priority=loop?185:145;source.volume=0;source.pitch=1;return source;
    }
    public static float HighWind(float altitude)
    {
        // Wind at hover above the roofs as well as at velocity. Terrain beds
        // fade well before that, preserving the previous speed-dependent rush.
        return .24f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(65,800,altitude));
    }
    public static Mix Policy(float altitude,float speed,CityDistricts.Kind district,FoleySurface surface,bool nearWater,int traffic,int people,bool night)
    {
        float ground=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(12,175,Mathf.Max(0,altitude)));
        float velocity=1-.68f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(15,95,speed));
        float spatial=ground*velocity,quiet=night?.7f:1;
        bool park=district==CityDistricts.Kind.Park||surface==FoleySurface.Dirt;
        bool water=nearWater||surface==FoleySurface.Water||surface==FoleySurface.Sand||district==CityDistricts.Kind.Beach;
        return new Mix{
            Street=spatial*(park?.43f:water?.5f:1)*quiet*.32f*Mathf.Clamp01(traffic/8f),
            Crowd=spatial*(water?.66f:1)*quiet*.31f*Mathf.Clamp01(people/7f),
            Park=park?spatial*.37f*(night?.62f:1):0,
            Water=water?spatial*.36f:0,
            AltitudeWind=HighWind(altitude)};
    }

    static float Noise(System.Random r)=>(float)(r.NextDouble()*2-1);
    static float Osc(float phase)=>Mathf.Sin(phase*2*Mathf.PI);
    static AudioClip Synthesize(Layer layer)
    {
        bool loop=(int)layer<LoopCount;
        float seconds=loop?LoopSeconds:layer==Layer.Alarm?.55f:layer==Layer.Cheer?.76f:.58f;
        int n=Mathf.RoundToInt(Rate*seconds);var a=new float[n];var r=new System.Random(19081+(int)layer*9127);
        float slow=0,mid=0,air=0,low=0,phase=0,phase2=0,form1=0,form2=0;
        for(int i=0;i<n;i++)
        {
            float t=i/(float)Rate,u=t/seconds,noise=Noise(r);
            low+=(noise-low)*.003f;slow+=(noise-slow)*.033f;mid+=(noise-mid)*.22f;air+=(noise-air)*.62f;
            float high=noise-mid,band=mid-slow,q=0;
            switch(layer)
            {
                case Layer.Street:
                    // Layered tire hiss and irregular pass-by swells, not a motor
                    // drone; existing per-vehicle sources remain the close engines.
                    q=(slow*.73f+band*.53f+high*.08f)*(.55f+.36f*Mathf.Pow(Mathf.Abs(Osc(t*.56f+.2f)),3))+
                      (low*.7f+slow*.18f)*(.35f+.6f*Mathf.Pow(Mathf.Max(0,Osc(t*.91f)),4));
                    break;
                case Layer.Crowd:
                    // Broad, distant overlapping breath pulses through two
                    // low formant-like bands. No sampled voices or spoken words.
                    form1+=(band-form1)*.15f;form2+=(band-form2)*.29f;
                    q=(form1*.9f+(form2-form1)*.55f+slow*.28f)*(.40f+.31f*Mathf.Abs(Osc(t*2.17f))+.23f*Mathf.Abs(Osc(t*3.11f+.29f)));
                    break;
                case Layer.Park:
                    // Leaf wash and irregular sparse, nonmelodic wildlife chirps.
                    float chirp=Mathf.Repeat(t+.09f,1.31f);
                    float gate=chirp<.13f?Mathf.Sin(chirp/.13f*Mathf.PI):0;
                    phase+=((1950+720*chirp/.13f+90*Osc(t*7))/Rate);
                    q=(slow*.55f+band*.68f+high*.14f)*(.35f+.55f*Mathf.Pow(Mathf.Abs(Osc(t*.71f)),2))+Osc(phase)*gate*.105f;
                    break;
                case Layer.Water:
                    float wave=.40f+.52f*Mathf.Pow(Mathf.Max(0,Osc(t*.47f+.1f)),2);
                    q=(slow*.74f+band*.64f+high*.15f)*wave+low*.42f;
                    break;
                case Layer.Alarm:
                case Layer.Cheer:
                case Layer.Disapproval:
                    // Short original voicing and breath: intentionally
                    // nonverbal, no language or reference to any performer.
                    float f=layer==Layer.Alarm?330+115*Mathf.Sin(u*Mathf.PI)-150*u:
                            layer==Layer.Cheer?235+140*Mathf.Sin(u*Mathf.PI):200-48*u;
                    phase+=f/Rate;phase2+=(f*1.94f+3)/Rate;
                    float voice=(Osc(phase)*.44f+Osc(phase2)*.13f+Osc(phase*3)*.07f);
                    float env=Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*u)),1.15f);
                    float pulse=layer==Layer.Cheer?.62f+.38f*Mathf.Abs(Osc(t*4.2f)):1;
                    q=(voice*.67f+band*.55f+high*.11f)*env*pulse*(.86f+.12f*Osc(t*19));
                    break;
            }
            float envelope=loop?1:Mathf.Clamp01(t*90)*Mathf.Clamp01((seconds-t)*25);
            q*=envelope*1.55f;
            a[i]=q/(1+Mathf.Abs(q));
        }
        if(loop)
        {
            // Continuous endpoints with equal values and a short eased seam.
            float seam=(a[0]+a[n-1])*.5f;int k=Rate/25;
            for(int i=0;i<k;i++){float w=Mathf.SmoothStep(0,1,i/(float)(k-1));a[i]=Mathf.Lerp(seam,a[i],w);a[n-1-i]=Mathf.Lerp(seam,a[n-1-i],w);}
        }
        var clip=AudioClip.Create("Peak original city "+layer,n,1,Rate,false);clip.SetData(a,0);return clip;
    }

    void Refresh(Vector3 p,float speed,FoleySurface surface,CityGame game)
    {
        nextMix=Time.time+.36f;
        SceneSample scene=default;scene.trafficPosition=scene.peoplePosition=p;
        float altitude=Mathf.Max(0,p.y);
        var district=CityDistricts.Classify(p);
        // No population polling high above the city, where these beds are silent.
        if(altitude<175&&game&&game.Life)scene=game.Life.CollectCityAmbience(p,84);
        Vector3 park=p+Vector3.right*13,water=p+Vector3.forward*17;
        bool nearWater=surface==FoleySurface.Water||surface==FoleySurface.Sand;
        if(altitude<175&&game&&game.City)
        {
            // Sample the actual waterfront, not a marker attached to the hero.
            // The city streamer already has a lightweight land/water index.
            if(game.City.IsBackdropWater(p))nearWater=true;
            if(!nearWater&&(district==CityDistricts.Kind.Waterfront||district==CityDistricts.Kind.Beach))
            {
                for(int i=0;i<8;i++)
                {
                    var q=new Vector3(p.x,0,p.z)+Quaternion.Euler(0,i*45,0)*Vector3.forward*45;
                    if(game.City.IsBackdropWater(q)){nearWater=true;water=q;break;}
                }
            }
        }
        park.y=Mathf.Min(p.y,3)+1;water.y=.3f;
        LastScene=scene;LastMix=Policy(altitude,speed,district,surface,nearWater,scene.traffic,scene.people,game&&game.Look&&game.Look.Night);
        target[0]=LastMix.Street;target[1]=LastMix.Crowd;target[2]=LastMix.Park;target[3]=LastMix.Water;
        anchor[0]=scene.trafficPosition;anchor[1]=scene.peoplePosition;anchor[2]=park;anchor[3]=water;
        if(scene.reactionId!=0)TryReaction(scene.reactionId,scene.reactionPosition,scene.reaction);
    }

    public void Tick(Vector3 p,float speed,FoleySurface surface,CityGame game,float dt,float volume)
    {
        if(!initialised||paused||dt<=0)return;
        if(Time.time>=nextMix)Refresh(p,speed,surface,game);
        float fade=1-Mathf.Exp(-dt*3.6f);
        for(int i=0;i<LoopCount;i++)
        {
            var source=loops[i];float wanted=target[i]*volume;
            if(wanted>.002f)
            {
                if(!placed[i]||Vector3.Distance(source.transform.position,anchor[i])>110)
                {source.volume=0;source.transform.position=anchor[i];placed[i]=true;}
                else source.transform.position=Vector3.Lerp(source.transform.position,anchor[i],fade);
                if(source.clip!=clips[i])source.clip=clips[i];
                if(!started[i]){source.Play();started[i]=true;}
            }
            source.volume=volume<=.001f?0:Mathf.Lerp(source.volume,wanted,fade);
            if(wanted<.002f&&source.volume<.002f){source.volume=0;source.Stop();placed[i]=started[i]=false;}
        }
        for(int i=0;i<ReactionCount;i++)
        {
            if(Time.time>=voiceUntil[i]){reactionGain[i]=0;reactionVoices[i].Stop();}
            reactionVoices[i].volume=reactionGain[i]*volume;
        }
    }

    public static bool NotifyReaction(int actorId,Vector3 at,Reaction kind)
        =>Instance&&Instance.TryReaction(actorId,at,kind);
    bool TryReaction(int actorId,Vector3 at,Reaction kind)
    {
        if(!initialised||!hero||paused||Time.timeScale<=0||PeakFoley.Volume<=.001f||actorId==0||
           Time.time<nextReaction||(hero.transform.position-at).sqrMagnitude>36*36)return false;
        for(int i=0;i<cooldownIds.Length;i++)if(cooldownIds[i]==actorId&&Time.time<cooldownEnds[i])return false;
        int slot=-1;for(int i=0;i<ReactionCount;i++)if(Time.time>=voiceUntil[i]){slot=i;break;}
        if(slot<0)return false;
        nextReaction=Time.time+1.2f;
        int k=(cooldownCursor++&int.MaxValue)%cooldownIds.Length;cooldownIds[k]=actorId;cooldownEnds[k]=Time.time+5.8f;
        var source=reactionVoices[slot];
        source.transform.position=at;source.clip=clips[LoopCount+(int)kind];
        source.pitch=.91f+.05f*((reactionSerial++&int.MaxValue)%5);
        reactionGain[slot]=kind==Reaction.Alarm?.47f:.35f;
        source.volume=reactionGain[slot]*PeakFoley.Volume;
        voiceUntil[slot]=Time.time+source.clip.length/source.pitch+.05f;
        source.Play();ReactionEvents++;LastReactionPosition=at;return true;
    }

    public void SetPaused(bool value)
    {
        if(!initialised||paused==value)return;paused=value;
        foreach(var source in loops)if(value)source.Pause();else source.UnPause();
        foreach(var source in reactionVoices)if(value)source.Pause();else source.UnPause();
    }
    public void ResetCityAudio()
    {
        if(!initialised)return;
        nextMix=nextReaction=0;LastScene=default;LastMix=default;
        Array.Clear(target,0,target.Length);Array.Clear(placed,0,placed.Length);Array.Clear(started,0,started.Length);
        Array.Clear(cooldownIds,0,cooldownIds.Length);Array.Clear(cooldownEnds,0,cooldownEnds.Length);
        Array.Clear(reactionGain,0,reactionGain.Length);Array.Clear(voiceUntil,0,voiceUntil.Length);
        foreach(var s in loops){s.Stop();s.volume=0;}foreach(var s in reactionVoices){s.Stop();s.volume=0;}
    }
    void OnDisable(){ResetCityAudio();}
    void OnDestroy()
    {
        if(Instance==this)Instance=null;
        foreach(var s in loops)if(s)Destroy(s.gameObject);foreach(var s in reactionVoices)if(s)Destroy(s.gameObject);
        foreach(var c in clips)if(c)Destroy(c);
    }
#if PEAK_AUTOTEST
    public bool ValidateWaveforms(out string report)
    {
        report="";float[] power=new float[clips.Length];
        for(int i=0;i<clips.Length;i++)
        {
            var c=clips[i];if(!c||c.channels!=1||c.frequency!=Rate||c.samples<=2000)return false;
            var data=new float[c.samples];c.GetData(data,0);double sum=0;float peak=0;
            foreach(float x in data){if(float.IsNaN(x)||float.IsInfinity(x))return false;sum+=x*x;peak=Mathf.Max(peak,Mathf.Abs(x));}
            float rms=(float)Math.Sqrt(sum/data.Length);power[i]=rms;
            if(rms<.015f||peak>.98f||Mathf.Abs(data[0]-data[data.Length-1])>.002f)return false;
            report+=(Layer)i+":"+rms.ToString("F3")+"/"+peak.ToString("F3")+" ";
        }
        return true;
    }
    public void WriteSourcePreview(string path,AudioClip originalWind)
    {
        // This file uses the actual generated PCM clips, not an audio recording
        // of the rendered scene. Sequential layers: street, park, shore, reactions, wind.
        var pcm=new float[clips.Length+1][];for(int i=0;i<clips.Length;i++)
        {pcm[i]=new float[clips[i].samples];clips[i].GetData(pcm[i],0);}
        if(originalWind&&originalWind.frequency==Rate){pcm[7]=new float[originalWind.samples];originalWind.GetData(pcm[7],0);}
        using(var f=new System.IO.BinaryWriter(System.IO.File.Open(path,System.IO.FileMode.Create)))
        {
            int length=Rate*20;f.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));f.Write(36+length*2);
            f.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));f.Write(16);f.Write((short)1);f.Write((short)1);
            f.Write(Rate);f.Write(Rate*2);f.Write((short)2);f.Write((short)16);
            f.Write(System.Text.Encoding.ASCII.GetBytes("data"));f.Write(length*2);
            float Read(int k,int i)=>pcm[k]==null?0:pcm[k][i%pcm[k].Length];
            for(int i=0;i<length;i++)
            {
                int scene=i/(Rate*4),j=i%(Rate*4);
                float t=j/(float)Rate,q=0;
                if(scene==0)q=.62f*Read(0,j)+.49f*Read(1,j);
                if(scene==1)q=.72f*Read(2,j);
                if(scene==2)q=.72f*Read(3,j);
                if(scene==3)
                {
                    int reaction=Mathf.Min(2,Mathf.FloorToInt(t/1.25f)),idx=j-reaction*(Rate*5/4);
                    if(idx<pcm[4+reaction].Length)q=.78f*pcm[4+reaction][idx];
                }
                if(scene==4)q=.65f*Read(7,j);
                float fade=Mathf.Clamp01(t*9)*Mathf.Clamp01((4-t)*9);
                f.Write((short)Mathf.RoundToInt(Mathf.Clamp(q*fade,-1,1)*32767));
            }
        }
    }
#endif
}