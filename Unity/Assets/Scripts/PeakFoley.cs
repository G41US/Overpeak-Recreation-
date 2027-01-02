using System;
using System.Collections.Generic;
using UnityEngine;

// All sounds are original procedural Foley, not sampled recordings or music.
// One hero rig, six positional one-shot voices and four nearest traffic loops; no per-frame sound allocation.
[DefaultExecutionOrder(150)]
public sealed class PeakFoley : MonoBehaviour
{
    public struct VehicleSample
    {
        public int id; public Vector3 position; public float speed; public string kind;
        public VehicleSample(int id,Vector3 position,float speed,string kind){this.id=id;this.position=position;this.speed=speed;this.kind=kind;}
    }
    enum Zone { City, MainCity, Park, Water, Beach, Airport }
    enum Sound { Hard,Dirt,Sand,Water,Impact,Metal,Land,Slide,Wind,Cape,City,MainCity,Park,WaterAmbience,Beach,Airport,Rain,Engine,Train,Boat,Helicopter,Airliner,Brake,Horn,LaserStart,LaserLoop,LaserImpact,IceStart,IceLoop,IceImpact,Throw }
    static readonly float[] SprintEvents={.208f,.458f}, WalkEvents={.417f,.933f,1.483f,2.033f,2.5f,3.033f,3.567f,4.133f}, SlideEvents={.167f};
    const int SampleRate=16000,OneShotCap=6,VehicleCap=4;
    readonly List<VehicleSample> candidates=new List<VehicleSample>(128);
    readonly Dictionary<Sound,AudioClip[]> bank=new Dictionary<Sound,AudioClip[]>();
    AudioSource[] shots=new AudioSource[OneShotCap],traffic=new AudioSource[VehicleCap];
    readonly float[] shotGain=new float[OneShotCap];
    readonly int[] ids=new int[VehicleCap];
    readonly float[] previousTrafficSpeed=new float[VehicleCap],trafficGain=new float[VehicleCap],trafficPitch=new float[VehicleCap],nextHorn=new float[VehicleCap];
    readonly Sound[] trafficSound=new Sound[VehicleCap];
    AudioSource wind,cape,ambienceA,ambienceB,beam,rain;
    PeakPlayer player;RecoveredFlightHero hero;CharacterController body;
    LowAltitudeFlightEffects environmentalWake;
    PeakCityAmbience cityAmbience;
    bool appPaused;
    public PeakCityAmbience CityAmbience=>cityAmbience;
    public float AltitudeWindGain{get;private set;}
    public float ActualWindVolume=>wind?wind.volume:0;
#if PEAK_AUTOTEST
    public AudioClip OriginalWindSource=>wind?wind.clip:null;
#endif
    Zone zone=Zone.City;FoleySurface surface=FoleySurface.Hard;
    Vector3 lastPosition;float nextSurface,nextTraffic,previousSpeed,oldClock,zoneBlend=1,feedback,impactAt=-100,laserImpactAt=-100;
    int oldClip=-1,shotIndex,variation;bool oldGround,oldBeam,oldIce,hasPosition,paused,haveZone;
    string oldPower="";float oldPowerStarted;
    bool blendToB;
    public static PeakFoley Instance{get;private set;}
    static float cachedVolume=-1;
    public static float Volume{get{if(cachedVolume<0)cachedVolume=Mathf.Clamp01(PlayerPrefs.GetFloat("peak.sfxVolume",.85f));return cachedVolume;}}
    public static void SetVolume(float value)
    {
        cachedVolume=Mathf.Clamp01(value);PlayerPrefs.SetFloat("peak.sfxVolume",cachedVolume);PlayerPrefs.Save();
    }
    public static float Feedback=>Instance?Instance.feedback:0;
    public int FootstepCount{get;private set;}
    public int ImpactCount{get;private set;}
    public int PowerCount{get;private set;}
    public int VoiceCap=>OneShotCap+VehicleCap+6;
    public int ActiveVehicleVoices{get{int n=0;foreach(var s in traffic)if(s&&s.isPlaying&&s.volume>.005f)n++;return n;}}
    public string Status=>zone+" / "+surface+" · "+ActiveVehicleVoices+"/"+VehicleCap+" traffic voices";
    public static bool PolicySelfTest()=>FoleySurfaceGrid.SelfTest()&&Crosses(.18f,.22f,.67f,.208f)&&Crosses(.63f,.9f,.67f,.208f)&&!Crosses(.22f,.25f,.67f,.208f)&&!Crosses(.45f,.2f,.67f,.208f);

    void Awake()
    {
        player=GetComponent<PeakPlayer>();hero=GetComponent<RecoveredFlightHero>();body=GetComponent<CharacterController>();Instance=this;if(player)player.AnimationEvent+=OriginalMotionCue;
        wind=Voice("Velocity wind",false,true);cape=Voice("Cape flutter",false,true);
        ambienceA=Voice("Environmental area A",false,true);ambienceB=Voice("Environmental area B",false,true);
        beam=Voice("Power loop",false,true);rain=Voice("Rain",false,true);
        for(int i=0;i<shots.Length;i++)shots[i]=Voice("Positional SFX "+i,true,false);
        for(int i=0;i<traffic.Length;i++){traffic[i]=Voice("Nearby vehicle "+i,true,true);ids[i]=int.MinValue;}
        // Generate exactly once. No protected soundtrack, sampled audio or external file is accessed.
        foreach(Sound s in Enum.GetValues(typeof(Sound)))
        {
            int count=s==Sound.Hard?6:s==Sound.Dirt?8:s==Sound.Sand?6:1;
            var clips=new AudioClip[count];for(int i=0;i<count;i++)clips[i]=Make(s,i);
            bank.Add(s,clips);
        }
        Loop(wind,Sound.Wind);Loop(cape,Sound.Cape);Loop(ambienceA,Sound.City);Loop(rain,Sound.Rain);
        cityAmbience=gameObject.AddComponent<PeakCityAmbience>();cityAmbience.Initialize(player);
        oldGround=body&&body.isGrounded;
    }
    AudioSource Voice(string label,bool positional,bool loop)
    {
        var obj=new GameObject(label);
        // World-space emitters must not follow the hero after the hit.
        if(!positional)obj.transform.SetParent(transform,false);
        var source=obj.AddComponent<AudioSource>();source.playOnAwake=false;source.loop=loop;
        source.spatialBlend=positional?1:0;source.rolloffMode=AudioRolloffMode.Linear;
        source.minDistance=2;source.maxDistance=95;source.dopplerLevel=0;source.priority=positional?160:90;
        source.volume=0;return source;
    }
    static bool Looping(Sound s)=>s==Sound.Wind||s==Sound.Cape||s==Sound.City||s==Sound.MainCity||s==Sound.Park||s==Sound.WaterAmbience||s==Sound.Beach||s==Sound.Airport||s==Sound.Rain||
        s==Sound.Engine||s==Sound.Train||s==Sound.Boat||s==Sound.Helicopter||s==Sound.Airliner||s==Sound.LaserLoop||s==Sound.IceLoop;
    static float Duration(Sound s)
    {
        if(Looping(s))return s==Sound.Engine||s==Sound.Train||s==Sound.Helicopter||s==Sound.Boat?2:4;
        switch(s){case Sound.Hard:return .17f;case Sound.Dirt:return .22f;case Sound.Sand:return .31f;case Sound.Water:return .55f;
        case Sound.Impact:case Sound.Metal:return .35f;case Sound.Land:return .66f;case Sound.Slide:return .48f;
        case Sound.Brake:return .65f;case Sound.Horn:return .3f;case Sound.Throw:return .38f;default:return .3f;}
    }
    static float Sin(float hz,float t)=>Mathf.Sin(hz*t*2*Mathf.PI);
    static AudioClip Make(Sound s,int variant)
    {
        float duration=Duration(s);int n=(int)(duration*SampleRate);var a=new float[n];bool loop=Looping(s);
        var rnd=new System.Random(42931+((int)s+1)*7907+variant*499);float slow=0,mid=0,bass=0;
        float v=.88f+variant*.045f;
        for(int i=0;i<n;i++)
        {
            float t=i/(float)SampleRate,noise=(float)(rnd.NextDouble()*2-1);
            slow+=(noise-slow)*.035f;mid+=(noise-mid)*.24f;bass+=(noise-bass)*.004f;
            float hf=noise-mid,e=Mathf.Exp(-t*14),q=0;
            switch(s)
            {
                case Sound.Hard:q=(hf*.43f+mid*.28f+Sin(124*v,t)*.34f)*Mathf.Exp(-t*31)+(mid*.32f)*Mathf.Exp(-Mathf.Max(0,t-.065f)*42)*(t>.065f?1:0);break;
                case Sound.Dirt:q=(mid*.65f+hf*.15f+Sin(76*v,t)*.19f)*Mathf.Exp(-t*18)*(1+.3f*Sin(75*v,t));break;
                case Sound.Sand:q=(mid*.69f+hf*.34f)*Mathf.Exp(-t*10)*(.8f+.24f*Sin(23*v,t));break;
                case Sound.Water:q=(hf*.4f+mid*.55f+slow*.38f)*Mathf.Exp(-t*7)*(1+.5f*Sin(19,t));break;
                case Sound.Impact:q=(mid*.52f+Sin(61,t)*.43f+hf*.32f)*e;break;
                case Sound.Metal:q=(hf*.53f+Sin(189,t)*.24f+Sin(429,t)*.14f+Sin(77,t)*.25f)*Mathf.Exp(-t*13);break;
                case Sound.Land:q=(Sin(44,t)*.6f+mid*.75f+slow*.5f)*Mathf.Exp(-t*7);break;
                case Sound.Slide:q=(hf*.48f+mid*.6f)*Mathf.Exp(-t*5)*(.75f+.24f*Sin(38,t));break;
                case Sound.Wind:q=(mid*.62f+slow*.82f+hf*.12f)*(.75f+.22f*Sin(.5f,t));break;
                case Sound.Cape:q=(mid*.76f+hf*.22f)*(.28f+.68f*Mathf.Pow(Mathf.Abs(Sin(3.5f,t)),6));break;
                case Sound.City:q=slow*.7f+mid*.14f+Sin(51,t)*.085f+Sin(94,t)*.045f;break;
                case Sound.MainCity:q=slow*.72f+mid*.23f+Sin(43,t)*.12f+Sin(86,t)*.05f;break;
                case Sound.Park:q=mid*.15f+slow*.55f+Sin(1830+100*Sin(.75f,t),t)*.027f*Mathf.Pow(Mathf.Max(0,Sin(.5f,t)),17);break;
                case Sound.WaterAmbience:q=(mid*.52f+slow*.65f)*(.4f+.3f*Sin(.5f,t));break;
                case Sound.Beach:q=(mid*.57f+slow*.75f)*(.42f+.34f*Sin(.25f,t));break;
                case Sound.Airport:q=slow*.65f+bass*.7f+Sin(53,t)*.12f+Sin(107,t)*.08f;break;
                case Sound.Rain:q=hf*.44f+mid*.43f;break;
                case Sound.Engine:q=Sin(42,t)*.35f+Sin(84,t)*.18f+Sin(126,t)*.08f+slow*.46f;break;
                case Sound.Train:q=Sin(49,t)*.16f+mid*.42f+slow*.37f+hf*.12f*Mathf.Pow(Mathf.Abs(Sin(4,t)),8);break;
                case Sound.Boat:q=Sin(33.5f,t)*.33f+Sin(67,t)*.16f+mid*.28f+slow*.4f;break;
                case Sound.Helicopter:q=(slow*.72f+Sin(44,t)*.31f+mid*.22f)*(.25f+.72f*Mathf.Pow(Mathf.Abs(Sin(11,t)),5));break;
                case Sound.Airliner:q=slow*.75f+mid*.3f+Sin(63.5f,t)*.14f+Sin(127,t)*.1f;break;
                case Sound.Brake:q=(Sin(710-160*t,t)*.25f+hf*.55f+mid*.3f)*Mathf.Exp(-t*5);break;
                case Sound.Horn:q=(Sin(352,t)*.55f+Sin(528,t)*.23f+Sin(704,t)*.12f)*Mathf.Clamp01((duration-t)*18);break;
                case Sound.LaserStart:q=(Sin(230+430*t,t)*.47f+Sin(460+860*t,t)*.16f+mid*.17f)*Mathf.Exp(-t*5);break;
                case Sound.LaserLoop:q=Sin(240,t)*.23f+Sin(480,t)*.14f+mid*.23f+Sin(120,t)*.12f;break;
                case Sound.LaserImpact:q=(hf*.48f+mid*.48f+Sin(370,t)*.22f)*Mathf.Exp(-t*19);break;
                case Sound.IceStart:q=(hf*.3f+mid*.55f+Sin(940,t)*.2f)*Mathf.Exp(-t*7);break;
                case Sound.IceLoop:q=hf*.35f+mid*.25f+Sin(820,t)*.075f;break;
                case Sound.IceImpact:q=(hf*.62f+Sin(1049,t)*.18f+Sin(1661,t)*.13f)*Mathf.Exp(-t*16);break;
                case Sound.Throw:q=(mid*.66f+hf*.35f)*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/duration));break;
            }
            float envelope=loop?1:Mathf.Clamp01(t*350)*Mathf.Clamp01((duration-t)*22);
            float sample=q*envelope*1.6f;a[i]=sample/(1+Mathf.Abs(sample));
        }
        // Join the two ends using a short overlap ramp (avoids loop seam clicking).
        if(loop)
        {
            int k=SampleRate/40;float start=a[0];
            for(int i=0;i<k;i++){float t=(i+1)/(float)k;a[n-k+i]=Mathf.Lerp(a[n-k+i],start,t*t*(3-2*t));}
        }
        var clip=AudioClip.Create("Peak original "+s+" "+variant,n,1,SampleRate,false);clip.SetData(a,0);return clip;
    }
    void Loop(AudioSource source,Sound sound)
    {
        if(!source||!bank.TryGetValue(sound,out var a))return;
        if(source.clip==a[0]&&source.isPlaying)return;
        source.clip=a[0];source.loop=true;source.Play();
    }
    void Shot(Sound sound,Vector3 at,float gain,float pitch=1)
    {
        if(!bank.TryGetValue(sound,out var clips)||paused||Volume<=.001f)return;
        int slot=(shotIndex++&int.MaxValue)%shots.Length;var source=shots[slot];source.Stop();source.transform.position=at;source.clip=clips[(variation++&int.MaxValue)%clips.Length];
        source.pitch=Mathf.Clamp(pitch,.65f,1.5f);shotGain[slot]=Mathf.Clamp01(gain);source.volume=shotGain[slot]*Volume;source.Play();
    }
    void OriginalMotionCue(string marker,Vector3 at)
    {
        // Source launch/reversal cue timing, with a distinct softer original synthesized thump.
        // The full condensation/boom still belongs only to the actual high-speed crossing.
        if(marker=="SFX_SonicBoom") {Shot(Sound.Impact,at,.35f,.92f);Shot(Sound.Throw,at,.36f,1.1f);feedback=Mathf.Max(feedback,.18f);}
    }
    public static void EmitImpact(Vector3 at,float strength,bool metal=false)
    {
        var self=Instance;if(!self)return;
        if(Time.time-self.impactAt<.085f)return;self.impactAt=Time.time;
        self.ImpactCount++;self.Shot(metal?Sound.Metal:Sound.Impact,at,Mathf.Clamp(.35f+strength/120,.35f,.87f));
        if((at-self.transform.position).sqrMagnitude<16*16)self.feedback=Mathf.Max(self.feedback,Mathf.Clamp(strength/70,.1f,1.1f));
    }
    public static void EmitPower(string name,Vector3 at)
    {
        var self=Instance;if(!self||string.IsNullOrEmpty(name))return;
        bool ice=name.IndexOf("ice",StringComparison.OrdinalIgnoreCase)>=0,impact=name.IndexOf("impact",StringComparison.OrdinalIgnoreCase)>=0;
        bool laser=name.IndexOf("laser",StringComparison.OrdinalIgnoreCase)>=0;
        if(impact&&Time.time-self.laserImpactAt<.12f)return;if(impact)self.laserImpactAt=Time.time;
        if(impact){self.PowerCount++;self.Shot(ice?Sound.IceImpact:Sound.LaserImpact,at,.48f);}
        else if(ice||laser){self.PowerCount++;self.Shot(ice?Sound.IceStart:Sound.LaserStart,at,.58f);}
        else if(name.IndexOf("throw",StringComparison.OrdinalIgnoreCase)>=0){self.PowerCount++;self.Shot(Sound.Throw,at,.56f);}
    }
    public static bool Crosses(float old,float current,float duration,float marker)
    {
        if(duration<=0||marker<0||marker>=duration||current<old||current-old>duration*1.5f)return false;
        return Mathf.FloorToInt((current-marker)/duration)>Mathf.FloorToInt((old-marker)/duration);
    }
    static Sound StepSound(FoleySurface s)=>s==FoleySurface.Dirt?Sound.Dirt:s==FoleySurface.Sand?Sound.Sand:s==FoleySurface.Water?Sound.Water:Sound.Hard;
    void Steps()
    {
        if(!hero||!body)return;
        int clip=hero.CurrentClip;float clock=hero.AnimationTime,duration=hero.AnimationDuration;
        float[] events=clip==1729?SprintEvents:clip==1888?WalkEvents:clip==1730?SlideEvents:null;
        if(events!=null&&oldClip==clip&&body.isGrounded&&!player.Flying)
            foreach(float marker in events)if(Crosses(oldClock,clock,duration,marker))
            {
                FootstepCount++;Shot(clip==1730?Sound.Slide:StepSound(transform.position.y>5?FoleySurface.Hard:surface),transform.position,clip==1729?.55f:.38f,1+((variation%5)-2)*.045f);
            }
        oldClip=clip;oldClock=clock;
    }
    static bool NearAirport(Vector3 p)
    {
        // Same origin/projection as the NYC map pack, existing JFK/LaGuardia airport areas.
        float lat=40.758f+p.z/110540,lon=-73.9855f+p.x/84322;
        return lat>40.627f&&lat<40.662f&&lon>-73.807f&&lon<-73.754f||
               lat>40.761f&&lat<40.785f&&lon>-73.894f&&lon<-73.853f;
    }
    Zone FindZone(Vector3 p)
    {
        if(surface==FoleySurface.Sand)return Zone.Beach;if(surface==FoleySurface.Water)return Zone.Water;if(NearAirport(p))return Zone.Airport;
        if(surface==FoleySurface.Dirt)return Zone.Park;return Mathf.Abs(p.x)<1750&&p.z>-7200&&p.z<2000?Zone.MainCity:Zone.City;
    }
    static Sound ZoneSound(Zone z)=>z==Zone.Beach?Sound.Beach:z==Zone.Water?Sound.WaterAmbience:z==Zone.Park?Sound.Park:z==Zone.Airport?Sound.Airport:z==Zone.MainCity?Sound.MainCity:Sound.City;
    static Sound CarrierSound(string kind)=>kind=="Train"?Sound.Train:kind=="Boat"?Sound.Boat:kind=="Helicopter"?Sound.Helicopter:kind=="Airliner"||kind=="Biplane"?Sound.Airliner:Sound.Engine;
    void UpdateTraffic(Vector3 p)
    {
        candidates.Clear();var game=CityGame.Instance;if(game&&game.Life)game.Life.CollectAudioCarriers(candidates,p,95);
        // Four minimum selection passes without sorting allocations; preserve channels by stable instance ID.
        int count=Mathf.Min(VehicleCap,candidates.Count);
        for(int i=0;i<count;i++)
        {
            int best=i;float d=(candidates[i].position-p).sqrMagnitude;
            for(int j=i+1;j<candidates.Count;j++){float v=(candidates[j].position-p).sqrMagnitude;if(v<d){best=j;d=v;}}
            var tmp=candidates[i];candidates[i]=candidates[best];candidates[best]=tmp;
        }
        for(int slot=0;slot<VehicleCap;slot++)
        {
            bool keep=false;for(int j=0;j<count;j++)if(candidates[j].id==ids[slot]){keep=true;break;}
            if(!keep){ids[slot]=int.MinValue;trafficGain[slot]=0;}
        }
        for(int i=0;i<count;i++)
        {
            var sample=candidates[i];int slot=Array.IndexOf(ids,sample.id);
            if(slot<0)slot=Array.IndexOf(ids,int.MinValue);if(slot<0)continue;
            var source=traffic[slot];bool changed=ids[slot]!=sample.id;ids[slot]=sample.id;
            var sound=CarrierSound(sample.kind);
            if(changed||trafficSound[slot]!=sound){trafficSound[slot]=sound;source.Stop();previousTrafficSpeed[slot]=sample.speed;Loop(source,sound);}
            source.transform.position=sample.position;
            float speed=Mathf.Max(0,sample.speed);float distance=Vector3.Distance(p,sample.position);
            trafficGain[slot]=Mathf.Lerp(.12f,.48f,Mathf.Clamp01(speed/18))*(1-Mathf.Clamp01(distance/95));
            trafficPitch[slot]=Mathf.Lerp(.78f,1.42f,Mathf.Clamp01(speed/(sound==Sound.Airliner?105:24)));
            if(sound==Sound.Engine&&distance<18&&Time.time>=nextHorn[slot]&&!changed&&previousTrafficSpeed[slot]-speed>3.2f)
            {
                nextHorn[slot]=Time.time+3;Shot(Sound.Brake,sample.position,.33f);
                if(distance<6&&speed<2)Shot(Sound.Horn,sample.position,.4f);
            }
            previousTrafficSpeed[slot]=speed;
        }
    }
    void Pause(bool value)
    {
        if(value==paused)return;paused=value;if(cityAmbience)cityAmbience.SetPaused(value);
        foreach(var source in shots)if(value)source.Pause();else source.UnPause();
        foreach(var source in traffic)if(value)source.Pause();else source.UnPause();
        foreach(var source in new[]{wind,cape,ambienceA,ambienceB,beam,rain})if(source){if(value)source.Pause();else source.UnPause();}
    }
    void OnApplicationPause(bool value){appPaused=value;Pause(appPaused||Time.timeScale<=0);}
    public void ResetFoley()
    {
        hasPosition=false;oldClip=-1;oldClock=0;oldGround=body&&body.isGrounded;oldBeam=false;oldIce=false;
        previousSpeed=0;feedback=0;oldPower="";if(beam)beam.Stop();if(cityAmbience)cityAmbience.ResetCityAudio();
        foreach(var src in shots)src.Stop();foreach(var src in traffic)src.Stop();
        for(int i=0;i<ids.Length;i++){ids[i]=int.MinValue;trafficGain[i]=0;}
    }
    void LateUpdate()
    {
        Pause(appPaused||Time.timeScale<=0);if(paused||!player||!player.View||Time.deltaTime<=0)return;
        float dt=Mathf.Min(.08f,Time.deltaTime),vol=Volume,speed=player.Speed;Vector3 p=transform.position;
        if(hasPosition&&Vector3.Distance(p,lastPosition)>Mathf.Max(12,speed*dt*4+4))ResetFoley();
        hasPosition=true;lastPosition=p;
        var game=CityGame.Instance;
        if(Time.time>=nextSurface)
        {
            nextSurface=Time.time+.32f;var classified=game&&game.City?game.City.AudioSurface(p):FoleySurface.Unknown;
            surface=classified==FoleySurface.Unknown?FoleySurface.Hard:classified;
            Zone wanted=FindZone(p);
            if(!haveZone||wanted!=zone)
            {
                haveZone=true;zone=wanted;blendToB=!blendToB;zoneBlend=0;
                Loop(blendToB?ambienceB:ambienceA,ZoneSound(zone));
            }
        }
        Steps();for(int i=0;i<shots.Length;i++)shots[i].volume=shotGain[i]*vol;
        bool grounded=body.isGrounded;
        float landing=player.LandingImpactSpeed;
        if(landing>=PeakFlightResponse.LandingThreshold)
        {Shot(surface==FoleySurface.Water?Sound.Water:Sound.Land,p,Mathf.Lerp(.22f,.95f,PeakFlightResponse.ImpactStrength(landing)));feedback=Mathf.Max(feedback,PeakFlightResponse.ImpactStrength(landing));}
        else if(oldSpeedWasAir(previousSpeed,speed)){Shot(Sound.Impact,p,.56f);feedback=Mathf.Max(feedback,.55f);}
        float fast=PeakFlightResponse.Wake(speed),air=Mathf.Clamp01(speed/70);
        if(!environmentalWake)environmentalWake=GetComponent<LowAltitudeFlightEffects>();
        float nearWind=environmentalWake?environmentalWake.EnvironmentalWind:0;
        AltitudeWindGain=player.Flying?PeakCityAmbience.HighWind(p.y):0;
        wind.volume=Ease(wind.volume,Mathf.Clamp01((player.Flying?.05f:.012f)+fast*.62f+nearWind*.18f+AltitudeWindGain),dt,vol);
        wind.pitch=.82f+fast*.62f+nearWind*.10f+AltitudeWindGain*.35f;
        cape.volume=Ease(cape.volume,(player.Flying?.07f:.018f)+air*.27f,dt,vol);cape.pitch=.8f+fast*.48f;
        zoneBlend=Mathf.MoveTowards(zoneBlend,1,dt*.7f);float areaGain=.28f*(1-Mathf.Clamp01(p.y/420)*.85f)*(1-fast*.60f)*vol;
        ambienceA.volume=areaGain*(blendToB?1-zoneBlend:zoneBlend);ambienceB.volume=areaGain*(blendToB?zoneBlend:1-zoneBlend);
        float rainGain=game&&game.Look?(game.Look.CurrentWeather==CityLook.Weather.Storm?.35f:game.Look.CurrentWeather==CityLook.Weather.Rain?.22f:0):0;
        rain.volume=Ease(rain.volume,rainGain,dt,vol);
        bool beamActive=player.BeamActive,ice=player.IceBeamActive;
        if(beamActive&&(!oldBeam||ice!=oldIce)){EmitPower(ice?"ice start":"laser start",p+Vector3.up*1.5f);Loop(beam,ice?Sound.IceLoop:Sound.LaserLoop);feedback=Mathf.Max(feedback,.22f);}
        beam.volume=Ease(beam.volume,beamActive?.32f:0,dt,vol);if(!beamActive&&beam.volume<.002f&&beam.isPlaying)beam.Stop();
        if(player.PowerPoseStarted!=oldPowerStarted||player.PowerPose!=oldPower)
        {
            oldPower=player.PowerPose;oldPowerStarted=player.PowerPoseStarted;
            if(oldPower=="carthrow")EmitPower("throw",p);
        }
        if(Time.time>=nextTraffic){nextTraffic=Time.time+.15f;UpdateTraffic(p);}
        for(int i=0;i<traffic.Length;i++)
        {
            var source=traffic[i];source.volume=Ease(source.volume,trafficGain[i],dt,vol);
            source.pitch=Mathf.Lerp(source.pitch,trafficPitch[i]<=0?1:trafficPitch[i],1-Mathf.Exp(-dt*7));
            if(ids[i]==int.MinValue&&source.volume<.005f&&source.isPlaying)source.Stop();
        }
        if(cityAmbience)cityAmbience.Tick(p,speed,surface,game,dt,vol);
        feedback*=Mathf.Exp(-dt*7);oldBeam=beamActive;oldIce=ice;previousSpeed=speed;oldGround=grounded;
    }
    bool oldSpeedWasAir(float before,float current)=>player.Flying&&player.FlightEngaged&&before>35&&current<before*.3f;
    static float Ease(float previous,float target,float dt,float volume)=>volume<=.001f?0:Mathf.Lerp(previous,Mathf.Clamp01(target)*volume,1-Mathf.Exp(-dt*9));
    void OnDestroy()
    {
        if(player)player.AnimationEvent-=OriginalMotionCue;
        if(Instance==this)Instance=null;
        foreach(var src in shots)if(src)Destroy(src.gameObject);foreach(var src in traffic)if(src)Destroy(src.gameObject);
        foreach(var clips in bank.Values)foreach(var clip in clips)if(clip)Destroy(clip);
    }
}
