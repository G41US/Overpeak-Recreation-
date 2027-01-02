using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

namespace OverPeak.World
{
    // Keeps the city around the hero in memory and nothing else. Worker threads build arrays and bake colliders;
    // the main thread turns them into meshes within a few milliseconds per frame.
    [ExecuteAlways] // so that OnDestroy also stops the threads after editor screenshots
    public sealed class CityStreamer : MonoBehaviour
    {
        private const int ChunkTiles=4;              // skyline tiles per side that share one draw call in the distance
        private const float FrameBudget=3f,UrgentBudget=9f; // milliseconds of uploads per frame
        private const float BehindGrace=2.5f;        // seconds a tile behind the camera survives, for quick looks around
        private const float SplitMargin=300f,MergeMargin=900f; // skyline chunks split into tiles this far outside the detail ring

        private enum Kind { Detail,Near,Skyline,Bake }
        private sealed class Job
        {
            public Kind kind; public Tile tile; public Chunk chunk; public CityBackdrop.Landmark landmark;
            public int quality,meshId,step; public bool split; public volatile bool cancelled; public float score;
            public CityBuffers data; public byte[] audioSurface; public Exception error; public Chunk fresh;
        }
        private sealed class Tile
        {
            public Vector2Int id; public Job detailJob,nearJob; public TileView view;
            public bool detail,near,solid,shown,failed,sectionsInstalled; public int nearQuality,streetFixtures,distantLamps; public float lastWanted,score;
            public readonly List<CityBreakableSection> sections=new List<CityBreakableSection>(); public Mesh bakingMesh; public byte[] audioSurface; public CityRoad[] roads; public Vector3[] lamps;
        }
        private sealed class TileView { public GameObject root,visual; public MeshFilter[] filters; public MeshRenderer[] renderers; public MeshCollider collider; public readonly long[] sizes=new long[Layers]; }
        private const int Buildings=0,Ground=1,FarTrees=2,RoofTrim=3,Props=4,FarLamps=5,LampPools=6,Layers=7;
        private sealed class Chunk
        {
            public Vector2Int id; public Job job; public GameObject root; public bool ready,split; public long bytes;
            public readonly MeshRenderer[] parts=new MeshRenderer[ChunkTiles*ChunkTiles]; public readonly List<Mesh> meshes=new List<Mesh>();
        }

        private CityPack pack; private CityMaterials materials; private CityBackdrop backdrop; private CityRings rings; private int quality=2; private Material lampPoolMaterial; private MaterialPropertyBlock lampPoolDamageBlock; private readonly Vector4[] lampPoolDamageCenters=new Vector4[CityBreakableSection.LampsPerTile]; private bool budgetLimited; private float retryBudgetAt; private long cinematicMeshBudget;
        private readonly Dictionary<Vector2Int,Tile> tiles=new Dictionary<Vector2Int,Tile>();
        private readonly Dictionary<Vector2Int,Chunk> chunks=new Dictionary<Vector2Int,Chunk>();
        private readonly HashSet<Vector2Int> chunkIds=new HashSet<Vector2Int>();
        private readonly List<Tile> leaving=new List<Tile>(); private readonly List<Chunk> leavingChunks=new List<Chunk>();
        private readonly Stack<TileView> views=new Stack<TileView>();
        private readonly Dictionary<int,Material[]> materialSets=new Dictionary<int,Material[]>();
        private readonly Stopwatch clock=new Stopwatch();
        private Job uploading; private bool loadingNow,essentialsOnly,lampsChanged; private float worstUpload,lastFrame; private long bytes;

        // Shared with the workers, guarded by `gate`.
        private readonly object gate=new object();
        private readonly List<Job> pending=new List<Job>(); private readonly Queue<Job> finished=new Queue<Job>();
        private readonly Stack<CityBuffers> spare=new Stack<CityBuffers>(); private int running; private bool stopping; private double workMs; private int workCount;
        private readonly Dictionary<Vector2Int,CityTile> contexts=new Dictionary<Vector2Int,CityTile>(); private readonly Queue<Vector2Int> contextOrder=new Queue<Vector2Int>();
        private Thread[] workers; private CityMesher mainMesher;

        public event Action<Vector2Int,CityRoad[]> RoadsLoaded; public event Action<Vector2Int> RoadsUnloaded;
        public readonly List<Vector3> LampSpots=new List<Vector3>();

        public static CityStreamer Create(CityPack pack,CityMaterials materials,byte[] land,byte[] landmarks)
        {
            var s=new GameObject("New York City").AddComponent<CityStreamer>();
            s.pack=pack;s.materials=materials;materials.StackGround();
            int ram=SystemInfo.systemMemorySize;s.cinematicMeshBudget=(long)Mathf.Clamp(ram>0?ram*.10f:400,320,800)*1024*1024;
            var poolShader=Shader.Find("Peak/CityLampPool");if(poolShader)s.lampPoolMaterial=new Material(poolShader){name="City distant lamp pools"};s.backdrop=new CityBackdrop(s.transform,materials,land,landmarks);s.Quality=2;
            foreach(var id in pack.Tiles)if(pack.HasSkyline(id.x,id.y))s.chunkIds.Add(ChunkOf(id));
            s.mainMesher=new CityMesher(s.Context);
            s.workers=new Thread[Mathf.Clamp(SystemInfo.processorCount-2,1,3)];
            for(int i=0;i<s.workers.Length+2;i++)s.spare.Push(new CityBuffers());
            for(int i=0;i<s.workers.Length;i++){s.workers[i]=new Thread(s.Work){IsBackground=true,Priority=System.Threading.ThreadPriority.BelowNormal,Name="City "+i};s.workers[i].Start();}
            return s;
        }

        // 0 low, 1 medium, 2 high. Near tiles are rebuilt in the background when it changes.
        // Verification/readout of baked-in street fixtures. Counts are only from resident near geometry.
        public int StreetFixtureCount
        {
            get{int sum=0;foreach(var t in tiles.Values)if(t.near)sum+=t.streetFixtures;return sum;}
        }
        public bool StreetFixturesWithinBudget
        {
            get{foreach(var t in tiles.Values)if(t.streetFixtures<0||t.streetFixtures>CityMesher.StreetFixtureCap)return false;return true;}
        }
        // Estimated uploaded visual mesh bytes only; the performance controller independently
        // guards total Unity memory and Android low-memory notifications.
        public long VisualMeshMB=>bytes>>20;
        public long CinematicMeshBudgetMB=>cinematicMeshBudget>>20;
        public bool CinematicBudgetLimited=>budgetLimited;
        public float DetailRadius=>rings.far;
        public float SkylineRadius=>rings.sky;
        public float PreloadSeconds=>rings.lead;
        public int DistantLampCount { get {int n=0;foreach(var t in tiles.Values)if(t.detail&&t.shown)n+=t.distantLamps;return n;} }
        public int ShownDetailCount {get{int n=0;foreach(var t in tiles.Values)if(t.shown)n++;return n;}}
        public int SkylineCount{get{int n=0;foreach(var c in chunks.Values)if(c.ready&&c.root)n++;return n;}}
        public int VisibleFarLampTiles {get{int n=0;foreach(var t in tiles.Values)if(t.view!=null&&t.shown&&t.view.renderers[FarLamps].enabled)n++;return n;}}
        public bool DistantLampsWithinBudget {get{foreach(var t in tiles.Values)if(t.distantLamps<0||t.distantLamps>CityMesher.DistantLampCap)return false;return true;}}
        public int DetailsBeyond(Vector3 point,float radius){int n=0;foreach(var t in tiles.Values)if(t.shown&&CityRings.Distance(t.id.x,t.id.y,1,point.x,point.z)>radius)n++;return n;}
        public int VisibleLampPoolTiles {get{int n=0;foreach(var t in tiles.Values)if(t.view!=null&&t.shown&&t.view.renderers[LampPools].enabled)n++;return n;}}
        public bool ContinuousLoadedBuildings
        {
            get
            {
                foreach(var t in tiles.Values)
                {
                    if(!pack.HasSkyline(t.id.x,t.id.y))continue;
                    if(!chunks.TryGetValue(ChunkOf(t.id),out var c)||!c.ready||!c.split)continue;
                    var b=c.parts[Slot(t.id)];if(b&&b.enabled==t.shown)return false;
                }
                return true;
            }
        }
        private void GuardCinematicBudget()
        {
            if(quality!=3)return;
            float now=Time.realtimeSinceStartup;
            if(!budgetLimited&&bytes>=cinematicMeshBudget)
            {
                budgetLimited=true;retryBudgetAt=now+90;rings=CityRings.For(2);rings.sky=CityRings.For(3).sky;
                Debug.LogWarning("PeakCityUltra: geometry budget reached, keeping skyline and trimming detail "+VisualMeshMB+"/"+CinematicMeshBudgetMB+" MB");
            }
            else if(budgetLimited&&now>=retryBudgetAt&&bytes<cinematicMeshBudget*.62)
            {
                budgetLimited=false;rings=CityRings.For(3);
            }
        }
        public int Quality
        {
            get=>quality;
            set
            {
                int requested=Mathf.Clamp(value,0,3);if(requested!=quality||rings.far<=0){quality=requested;budgetLimited=false;rings=CityRings.For(quality);}
                if(materials.city!=null){if(quality==0)materials.city.EnableKeyword("CITY_LOW");else materials.city.DisableKeyword("CITY_LOW");}
                foreach(var t in tiles.Values)if(t.view!=null){SetShadows(t.view);LampVisibility(t);}
            }
        }

        private static int FloorDiv(int a,int b)=>a>=0?a/b:-((b-1-a)/b);
        private static Vector2Int ChunkOf(Vector2Int tile)=>new Vector2Int(FloorDiv(tile.x,ChunkTiles),FloorDiv(tile.y,ChunkTiles));
        private static int Slot(Vector2Int tile){var c=ChunkOf(tile);return tile.x-c.x*ChunkTiles+(tile.y-c.y*ChunkTiles)*ChunkTiles;}

        // ---- every frame -----------------------------------------------------------------------------------------

        public void Tick(Vector3 hero,Vector3 cameraPosition,Vector3 cameraForward,Vector3 velocity)
        {
            velocity.y=0;GuardCinematicBudget();backdrop.Follow(hero,cameraPosition,quality==0?450:900);
            bool urgent=Choose(hero,cameraPosition,cameraForward,velocity);
            clock.Restart();Upload(urgent?UrgentBudget:quality==3?5f:FrameBudget);lastFrame=(float)clock.Elapsed.TotalMilliseconds;
            Release(2);
        }

        // Loads everything needed at this place before returning. For startup, teleports and editor pictures.
        // farRing=false leaves the distant detail to the following frames, which makes a teleport several times shorter.
        public void LoadNow(Vector3 position,Vector3 forward,bool farRing=true)
        {
            loadingNow=true;essentialsOnly=!farRing;
            try
            {
                backdrop.Follow(position,position,quality==0?450:900);
                var limit=Stopwatch.StartNew();
                while(limit.ElapsedMilliseconds<60000)
                {
                    GuardCinematicBudget();Choose(position,position,forward,Vector3.zero);Release(int.MaxValue);
                    Job job;lock(gate)job=Take();
                    if(job!=null)Execute(job,mainMesher);
                    clock.Restart();Upload(float.MaxValue);
                    bool idle;lock(gate)idle=pending.Count==0&&running==0&&finished.Count==0;
                    if(idle&&uploading==null&&job==null)
                    {
                        // One more look: finished work may have unlocked further work.
                        Choose(position,position,forward,Vector3.zero);lock(gate)idle=pending.Count==0&&running==0;
                        if(idle)break;
                    }
                    else if(job==null)Thread.Sleep(1);
                }
                Physics.SyncTransforms();
            }
            finally{loadingNow=essentialsOnly=false;}
        }

        public bool IsSolid(Vector3 p)
        {
            const float reach=6;
            for(int x=CityPack.TileOf(p.x-reach);x<=CityPack.TileOf(p.x+reach);x++)for(int z=CityPack.TileOf(p.z-reach);z<=CityPack.TileOf(p.z+reach);z++)
                if(pack.Has(x,z)&&!(tiles.TryGetValue(new Vector2Int(x,z),out var t)&&(t.solid||t.failed)))return false;
            for(int i=0;i<backdrop.landmarks.Count;i++)
            {
                var l=backdrop.landmarks[i];if(!l.ready&&(l.solid!=null||l.queued)&&(l.position-p).sqrMagnitude<(l.radius+20)*(l.radius+20))return false;
            }
            return true;
        }

        public bool IsBackdropWater(Vector3 p)=>backdrop!=null&&backdrop.IsOpenWater(p);

        // Foley uses the resident near tile's audio-only grid and the real road width/deck height.
        public FoleySurface AudioSurface(Vector3 p)
        {
            int tx=CityPack.TileOf(p.x),tz=CityPack.TileOf(p.z);
            if(!tiles.TryGetValue(new Vector2Int(tx,tz),out var t))return FoleySurface.Unknown;
            if(t.roads!=null)foreach(var road in t.roads)
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector3 a=road.points[i-1],b=road.points[i];float dx=b.x-a.x,dz=b.z-a.z;
                    float k=Mathf.Clamp01(((p.x-a.x)*dx+(p.z-a.z)*dz)/Mathf.Max(dx*dx+dz*dz,1e-4f));
                    float ex=a.x+dx*k-p.x,ez=a.z+dz*k-p.z;
                    float width=road.width*.5f+1.2f;
                    if(ex*ex+ez*ez<width*width&&Mathf.Abs(a.y+(b.y-a.y)*k-p.y)<2.8f)return FoleySurface.Hard;
                }
            return FoleySurfaceGrid.Read(t.audioSurface,p.x-tx*CityPack.TileSize,p.z-tz*CityPack.TileSize);
        }

        public string StreetName(Vector3 p)
        {
            string best="";float nearest=40;int tx=CityPack.TileOf(p.x),tz=CityPack.TileOf(p.z);
            for(int x=tx-1;x<=tx+1;x++)for(int z=tz-1;z<=tz+1;z++)
            {
                if(!tiles.TryGetValue(new Vector2Int(x,z),out var t)||t.roads==null)continue;
                foreach(var r in t.roads)
                {
                    if(r.name.Length==0)continue;
                    for(int i=1;i<r.points.Length;i++)
                    {
                        Vector3 a=r.points[i-1],b=r.points[i];float dx=b.x-a.x,dz=b.z-a.z,k=Mathf.Clamp01(((p.x-a.x)*dx+(p.z-a.z)*dz)/Mathf.Max(dx*dx+dz*dz,1e-4f));
                        float ex=a.x+dx*k-p.x,ez=a.z+dz*k-p.z,ey=(a.y+(b.y-a.y)*k-p.y)*.5f;if(ey>0)ey*=3; // a deck overhead is not where you stand
                        float d=Mathf.Sqrt(ex*ex+ez*ez+(p.y<20?ey*ey:0))-r.width*.5f;
                        if(d<nearest){nearest=d;best=r.name;}
                    }
                }
            }
            return best;
        }

        public string Stats
        {
            get
            {
                int detail=0,near=0,waiting,busy;double ms;foreach(var t in tiles.Values){if(t.detail)detail++;if(t.near)near++;}
                lock(gate){waiting=pending.Count;busy=running;ms=workCount>0?workMs/workCount:0;}
                return "detail "+detail+" near "+near+" sky "+chunks.Count+" | queue "+waiting+"+"+busy+" | mesh "+(bytes>>20)+" MB | job "+ms.ToString("0")+" ms, upload "+lastFrame.ToString("0.0")+" ms (worst step "+worstUpload.ToString("0.0")+")";
            }
        }

        public void Clear()
        {
            leaving.Clear();foreach(var t in tiles.Values)leaving.Add(t);foreach(var t in leaving)Unload(t);leaving.Clear();
            leavingChunks.Clear();foreach(var c in chunks.Values)leavingChunks.Add(c);foreach(var c in leavingChunks)DropChunk(c);leavingChunks.Clear();
            RefreshLamps();
        }

        private void OnDestroy()
        {
            if(workers==null)return;
            lock(gate){stopping=true;Monitor.PulseAll(gate);}
            foreach(var w in workers)w.Join(2000);
            workers=null;Clear();if(uploading!=null)Discard(uploading);uploading=null;
            while(finished.Count>0)Discard(finished.Dequeue());
            foreach(var m in bakes.Values)CityBackdrop.Dispose(m);bakes.Clear();
            while(views.Count>0)CityBackdrop.Dispose(views.Pop().root);
            backdrop.Destroy();if(lampPoolMaterial)CityBackdrop.Dispose(lampPoolMaterial);
        }

        // ---- what should exist -----------------------------------------------------------------------------------

        // Returns true when the hero is close to ground that is not ready.
        private bool Choose(Vector3 hero,Vector3 camera,Vector3 forward,Vector3 velocity)
        {
            float now=Time.realtimeSinceStartup;bool urgent=false; // real time: LoadNow calls this many times within one frame
            // Window that holds both rings including the look-ahead.
            float lead=rings.lead,reach=rings.far+CityRings.Hold;
            if(quality==3)reach+=Mathf.Min(800,velocity.magnitude*rings.detailLead);
            int x0=CityPack.TileOf(Mathf.Min(camera.x-reach,hero.x+velocity.x*lead-rings.near)),x1=CityPack.TileOf(Mathf.Max(camera.x+reach,hero.x+velocity.x*lead+rings.near));
            int z0=CityPack.TileOf(Mathf.Min(camera.z-reach,hero.z+velocity.z*lead-rings.near)),z1=CityPack.TileOf(Mathf.Max(camera.z+reach,hero.z+velocity.z*lead+rings.near));
            lock(gate)
            {
                for(int tz=z0;tz<=z1;tz++)for(int tx=x0;tx<=x1;tx++)
                {
                    var id=new Vector2Int(tx,tz);tiles.TryGetValue(id,out var t);if(t==null&&!pack.Has(tx,tz))continue;
                    bool near=rings.WantNear(tx,tz,hero,velocity,t!=null&&(t.near||t.nearJob!=null));
                    bool detail=near||!essentialsOnly&&rings.WantDetail(tx,tz,camera,forward,velocity,t!=null&&(t.detail||t.detailJob!=null));
                    if(!detail)continue;
                    if(t==null){t=new Tile{id=id};tiles.Add(id,t);}
                    t.lastWanted=now;if(t.failed)continue;
                    float distance=CityRings.Distance(tx,tz,1,hero.x,hero.z),path=near?CityRings.PathDistance(tx,tz,hero,velocity,rings.lead):0;
                    t.score=near?-10000+Mathf.Min(distance,path+300):distance+(CityRings.InView(tx,tz,camera,forward)?0:1500);
                    if(!t.detail&&t.detailJob==null)t.detailJob=Queue(new Job{kind=Kind.Detail,tile=t});
                    if(near&&(!t.near||t.nearQuality!=Mathf.Min(2,quality))&&t.nearJob==null)t.nearJob=Queue(new Job{kind=Kind.Near,tile=t,quality=Mathf.Min(2,quality)});
                    if(!near&&(t.near||t.nearJob!=null)){bool begun=t.near||t.nearJob.step>0;Cancel(ref t.nearJob);if(begun)DropNear(t);}
                    // The floor under the hero comes before anything one can only see.
                    if(t.detailJob!=null)t.detailJob.score=t.score;if(t.nearJob!=null)t.nearJob.score=t.score-(distance<150?400:-200);
                    if(!t.solid&&near&&distance<250)urgent=true;
                }
                ChooseSkyline(camera,velocity);
                for(int i=0;i<backdrop.landmarks.Count;i++)
                {
                    var l=backdrop.landmarks[i];if(l.solid==null)continue;
                    var ahead=hero+velocity*rings.lead;float r=l.radius+500;
                    if((l.position-hero).sqrMagnitude>r*r&&(l.position-ahead).sqrMagnitude>r*r)continue;
                    backdrop.StartCollider(l);Queue(new Job{kind=Kind.Bake,landmark=l,meshId=l.colliderMesh.GetInstanceID(),score=-20000});
                }
                if(pending.Count>0)Monitor.PulseAll(gate);
            }
            foreach(var t in tiles.Values)
            {
                if(t.lastWanted>=now)continue;
                if(t.detailJob!=null||t.nearJob!=null)lock(gate){Cancel(ref t.detailJob);Cancel(ref t.nearJob);}
                // A tile that only fell out of view stays a moment; one that is out of reach does not.
                bool close=CityRings.Distance(t.id.x,t.id.y,1,camera.x,camera.z)<rings.far+CityRings.Hold;
                if(!close||now-t.lastWanted>BehindGrace||essentialsOnly||loadingNow)leaving.Add(t);
            }
            return urgent;
        }

        private void ChooseSkyline(Vector3 camera,Vector3 velocity)
        {
            float size=ChunkTiles*CityPack.TileSize,sky=quality==3&&essentialsOnly?Mathf.Min(3500,rings.sky):rings.sky,reach=sky+size*.5f;
            int x0=Mathf.FloorToInt((camera.x-reach)/size),x1=Mathf.FloorToInt((camera.x+reach)/size),z0=Mathf.FloorToInt((camera.z-reach)/size),z1=Mathf.FloorToInt((camera.z+reach)/size);
            for(int cz=z0;cz<=z1;cz++)for(int cx=x0;cx<=x1;cx++)
            {
                var id=new Vector2Int(cx,cz);if(!chunkIds.Contains(id))continue;
                float d=ChunkDistance(id,camera),ahead=ChunkDistance(id,camera+velocity*rings.lead);chunks.TryGetValue(id,out var c);
                if(c==null){if(Mathf.Min(d,ahead)>sky)continue;c=new Chunk{id=id};chunks.Add(id,c);}
                float near=Mathf.Min(d,ahead);
                bool split=near<rings.far+(c.split||c.job!=null&&c.job.split?MergeMargin:SplitMargin);
                if(c.job!=null&&c.job.split!=split&&c.job.step==0)Cancel(ref c.job);
                if(c.job==null&&(!c.ready||c.split!=split))c.job=Queue(new Job{kind=Kind.Skyline,chunk=c,split=split});
                if(c.job!=null)c.job.score=split?-9000+d:c.ready?d:-4000+d*.5f; // boxes first: they are what hides an unfinished tile
            }
            foreach(var c in chunks.Values)if(ChunkDistance(c.id,camera)>rings.sky+size*.5f)leavingChunks.Add(c);
        }
        private static float ChunkDistance(Vector2Int id,Vector3 p)=>CityRings.Distance(id.x*ChunkTiles,id.y*ChunkTiles,ChunkTiles,p.x,p.z);

        private void Release(int most)
        {
            for(int i=0;i<leaving.Count&&i<most;i++)Unload(leaving[i]);leaving.Clear();
            for(int i=0;i<leavingChunks.Count;i++)DropChunk(leavingChunks[i]);leavingChunks.Clear();
            if(lampsChanged)RefreshLamps();
        }

        // ---- jobs ------------------------------------------------------------------------------------------------

        private Job Queue(Job job){pending.Add(job);return job;}        // call with the gate held
        private void Cancel(ref Job job){if(job==null)return;job.cancelled=true;pending.Remove(job);job=null;} // same

        // Best waiting job; bakes need no buffers and go first. Call with the gate held.
        private Job Take()
        {
            int best=-1;
            for(int i=0;i<pending.Count;i++)
            {
                var j=pending[i];if(j.kind!=Kind.Bake&&spare.Count==0)continue;
                if(best<0||j.score<pending[best].score)best=i;
            }
            if(best<0)return null;
            var job=pending[best];pending[best]=pending[pending.Count-1];pending.RemoveAt(pending.Count-1);
            if(job.kind!=Kind.Bake)job.data=spare.Pop();running++;return job;
        }

        private void Work()
        {
            var mesher=new CityMesher(Context);
            while(true)
            {
                Job job;
                lock(gate){while((job=stopping?null:Take())==null){if(stopping)return;Monitor.Wait(gate);}}
                Execute(job,mesher);
            }
        }

        private void Execute(Job job,CityMesher mesher)
        {
            long start=Stopwatch.GetTimestamp();
            try
            {
                if(job.kind==Kind.Bake)Physics.BakeMesh(job.meshId,false);
                else if(job.kind==Kind.Skyline)mesher.Skyline(pack,job.chunk.id.x,job.chunk.id.y,ChunkTiles,!job.split,job.data);
                else if(!job.cancelled)
                {
                    var data=pack.ReadDetail(job.tile.id.x,job.tile.id.y);
                    if(job.kind==Kind.Detail)mesher.Detail(data,job.data,()=>job.cancelled);else{mesher.Near(data,job.data,()=>job.cancelled,job.quality);if(!job.cancelled)job.audioSurface=FoleySurfaceGrid.Build(data);}
                }
            }
            catch(Exception e){job.error=e;}
            double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
            lock(gate){running--;workMs+=ms;workCount++;finished.Enqueue(job);}
        }

        private CityTile Context(int tx,int tz)
        {
            var id=new Vector2Int(tx,tz);
            lock(contexts)if(contexts.TryGetValue(id,out var known))return known;
            CityTile tile=null;try{tile=pack.Has(tx,tz)?pack.ReadContext(tx,tz):null;}catch(Exception){} // its own job reports it
            if(tile!=null){tile.Trees=null;tile.Ground=Array.FindAll(tile.Ground,g=>g.kind==CityGroundMesh.Base);}
            lock(contexts)
            {
                if(!contexts.ContainsKey(id)){contexts.Add(id,tile);contextOrder.Enqueue(id);}
                while(contextOrder.Count>120)contexts.Remove(contextOrder.Dequeue());
            }
            return tile;
        }

        // ---- results -> meshes -------------------------------------------------------------------------------------

        private void Upload(float budget)
        {
            while(true)
            {
                if(uploading==null)
                {
                    lock(gate){if(finished.Count==0)return;uploading=finished.Dequeue();}
                    if(!Current(uploading)){Discard(uploading);uploading=null;continue;}
                    if(uploading.error!=null){Fail(uploading);uploading=null;continue;}
                }
                double before=clock.Elapsed.TotalMilliseconds;
                bool more;
                if(!Current(uploading)){Discard(uploading);uploading=null;continue;}
                try{more=Step(uploading);}catch(Exception e){uploading.error=e;Fail(uploading);uploading=null;continue;}
                if(!more){Discard(uploading);uploading=null;}
                double after=clock.Elapsed.TotalMilliseconds;worstUpload=Mathf.Max(worstUpload*.999f,(float)(after-before));
                if(after>=budget)return;
            }
        }

        // A result nobody waits for any more is dropped. Collider meshes of vanished tiles are destroyed here, after their bake.
        private bool Current(Job j)
        {
            switch(j.kind)
            {
                case Kind.Detail:return j.tile.detailJob==j;
                case Kind.Near:return j.tile.nearJob==j;
                case Kind.Skyline:return j.chunk.job==j;
                default:return true;
            }
        }
        private void Discard(Job j)
        {
            if(j.fresh!=null){j.fresh.bytes=0;FreeChunk(j.fresh);j.fresh=null;}
            if(j.data==null)return;
            j.data.roads=null;lock(gate){spare.Push(j.data);j.data=null;Monitor.Pulse(gate);}
        }
        private void Fail(Job j)
        {
            string where=j.tile!=null?"tile "+j.tile.id:j.chunk!=null?"skyline "+j.chunk.id:"landmark "+j.landmark.name;
            Debug.LogWarning("City "+j.kind+" failed for "+where+": "+j.error.Message);
            Discard(j);
            if(j.tile!=null)
            {
                j.tile.failed=true;if(j.tile.detailJob==j)j.tile.detailJob=null;if(j.tile.nearJob==j)j.tile.nearJob=null;
            }
            else if(j.chunk!=null){j.chunk.job=null;j.chunk.ready=true;j.chunk.split=j.split;}
            else j.landmark.ready=true;
        }

        // One mesh at a time so that the budget can stop between them. Returns false when the job is finished.
        private bool Step(Job j)
        {
            int step=j.step++;var d=j.data;var t=j.tile;
            switch(j.kind)
            {
                case Kind.Detail:
                    if(t.view==null)t.view=TakeView(t.id);
                    if(step==0){Show(t,Buildings,d.A,0);InstallSections(t,d.sections);return true;}
                    if(step==1){Show(t,Ground,d.B,1);return true;}
                    if(step==2){Show(t,FarTrees,d.C,2);return true;}
                    if(step==3){Show(t,FarLamps,d.D,4);return true;}
                    if(lampPoolMaterial)Show(t,LampPools,d.E,5);t.distantLamps=d.distantLampCount;LampVisibility(t);t.detail=true;t.detailJob=null;Reveal(t);return false;
                case Kind.Near:
                    if(t.view==null)t.view=TakeView(t.id);
                    if(step==0)
                    {
                        InstallSections(t,d.sections);InstallLampSections(t,d.sections);
                        if(d.solid.t.n==0){t.solid=true;SetSectionsNear(t,true);return true;}
                        var mesh=CityUpload.Solid(d.solid.v.a,d.solid.v.n,d.solid.t.a,d.solid.t.n,"City");
                        t.bakingMesh=mesh;lock(gate){Queue(new Job{kind=Kind.Bake,tile=t,meshId=mesh.GetInstanceID(),score=t.score-500});Monitor.Pulse(gate);}
                        bakes[mesh.GetInstanceID()]=mesh;return true;
                    }
                    if(step==1){Show(t,RoofTrim,d.A,3);return true;}
                    Show(t,Props,d.B,4);
                    bool first=!t.near;t.near=true;t.nearQuality=j.quality;t.streetFixtures=d.streetFixtures;t.nearJob=null;t.audioSurface=j.audioSurface;t.roads=d.roads;t.lamps=d.lamps.ToArray();lampsChanged=true;
                    t.view.renderers[FarTrees].enabled=false;LampVisibility(t);
                    if(first)Notify(()=>RoadsLoaded?.Invoke(t.id,t.roads));
                    return false;
                case Kind.Bake:FinishBake(j);return false;
                default:return StepSkyline(j,step);
            }
        }
        private static void Notify(Action call){try{call();}catch(Exception e){Debug.LogException(e);}} // a listener must not break streaming

        private readonly Dictionary<int,Mesh> bakes=new Dictionary<int,Mesh>();
        private void FinishBake(Job j)
        {
            if(j.landmark!=null){j.landmark.collider.sharedMesh=j.landmark.colliderMesh;j.landmark.ready=true;return;}
            var mesh=bakes[j.meshId];bakes.Remove(j.meshId);var t=j.tile;
            if(t.bakingMesh!=mesh||t.view==null){CityBackdrop.Dispose(mesh);return;}
            var old=t.view.collider.sharedMesh;t.view.collider.sharedMesh=mesh;if(old!=null)CityBackdrop.Dispose(old);
            t.bakingMesh=null;t.solid=true;SetSectionsNear(t,true);
        }

        private void InstallSections(Tile t,List<CityBreakableSection.Spec> specs)
        {
            // Whichever job reaches upload first installs the same deterministic sections.
            // Do not recreate broken sections when near quality changes/detail finishes.
            if(t.sectionsInstalled)return;t.sectionsInstalled=true;
            foreach(var spec in specs)
            {
                if(spec.kind==CityBreakableSection.Kind.StreetLamp)continue;
                var section=CityBreakableSection.Create(t.view.root.transform,spec,materials.city,materials.landmark);
                section.SetVisible(t.shown);section.SetNear(t.solid);t.sections.Add(section);
            }
        }
        private void InstallLampSections(Tile t,List<CityBreakableSection.Spec> specs)
        {
            foreach(var spec in specs)
            {
                if(spec.kind!=CityBreakableSection.Kind.StreetLamp)continue;
                bool exists=false;foreach(var section in t.sections)if(section&&section.Type==spec.kind&&(section.LampFoot-t.view.root.transform.TransformPoint(spec.left)).sqrMagnitude<.01f){exists=true;break;}
                if(exists)continue;
                var lamp=CityBreakableSection.Create(t.view.root.transform,spec,materials.city,materials.landmark);
                lamp.SetVisible(t.shown);lamp.SetNear(t.solid);t.sections.Add(lamp);
            }
        }
        private void SetSectionsNear(Tile t,bool near){foreach(var section in t.sections)if(section)section.SetNear(near);}
        public CityBreakableSection FindBreakable(Vector3 point,CityBreakableSection.Kind kind,float maxDistance)
        {
            CityBreakableSection nearest=null;float best=maxDistance*maxDistance;
            foreach(var t in tiles.Values)
            {
                if(!t.solid||!t.shown)continue;
                foreach(var section in t.sections)
                {
                    if(!section||!section.CollisionEnabled||section.Type!=kind||section.Broken)continue;
                    float d=(section.transform.position-point).sqrMagnitude;if(d<best){nearest=section;best=d;}
                }
            }
            return nearest;
        }

        private void Show(Tile t,int layer,CityMeshBuffer b,int set)
        {
            var filter=t.view.filters[layer];if(filter.sharedMesh!=null){Count(t,filter,-1);CityBackdrop.Dispose(filter.sharedMesh);}
            bool any=b.indexCount>0;filter.sharedMesh=any?CityUpload.Mesh(b,"City"):null;
            var r=t.view.renderers[layer];r.enabled=any&&!(layer==FarTrees&&t.near)&&!(layer==FarLamps&&(quality!=3||t.near))&&!(layer==LampPools&&quality!=3);
            if(!any)return;
            int mask=0;for(int p=0;p<CityMeshBuffer.MaxParts;p++)if(b.parts[p].n>0)mask|=1<<p;
            r.sharedMaterials=Materials(set,mask);
            long size=b.v.n*36L+b.indexCount*(b.wide?4L:2L);t.view.sizes[layer]=size;bytes+=size;
        }
        private void LampVisibility(Tile t)
        {
            var v=t.view;if(v==null)return;
            v.renderers[FarLamps].enabled=quality==3&&!t.near&&v.filters[FarLamps].sharedMesh;
            v.renderers[LampPools].enabled=quality==3&&v.filters[LampPools].sharedMesh;
            RefreshLampPoolDamage(t);
        }
        private void RefreshLampPoolDamage(Tile t)
        {
            var v=t.view;if(v==null)return;
            // Each near tile has at most six selected breakable lamps. Shared scratch/block
            // is copied by SetPropertyBlock, so no per-lamp materials or persistent arrays.
            Array.Clear(lampPoolDamageCenters,0,lampPoolDamageCenters.Length);
            int n=0;foreach(var lamp in t.sections)
            {
                if(!lamp||lamp.Type!=CityBreakableSection.Kind.StreetLamp||!lamp.Broken)continue;
                if(n>=lampPoolDamageCenters.Length)break;
                Vector3 local=v.root.transform.InverseTransformPoint(lamp.LampLight);
                lampPoolDamageCenters[n++]=new Vector4(local.x,local.z,1,0);
            }
            if(lampPoolDamageBlock==null)lampPoolDamageBlock=new MaterialPropertyBlock();
            lampPoolDamageBlock.Clear();lampPoolDamageBlock.SetVectorArray("_BrokenLampCenters",lampPoolDamageCenters);
            v.renderers[LampPools].SetPropertyBlock(lampPoolDamageBlock);
        }
        public void NotifyLampPoolDamage(Transform tileRoot)
        {
            if(!tileRoot)return;
            foreach(var t in tiles.Values)if(t.view!=null&&t.view.root.transform==tileRoot){RefreshLampPoolDamage(t);return;}
        }
#if PEAK_AUTOTEST
        public bool TestLampPoolMask(CityBreakableSection lamp,bool expected)
        {
            if(!lamp||!CityMesher.TestLampPoolCenterUV())return false;
            foreach(var t in tiles.Values)
            {
                var v=t.view;if(v==null||v.root.transform!=lamp.transform.parent)continue;
                if(!v.filters[LampPools].sharedMesh)return false;
                var b=new MaterialPropertyBlock();v.renderers[LampPools].GetPropertyBlock(b);
                var data=b.GetVectorArray("_BrokenLampCenters");var p=v.root.transform.InverseTransformPoint(lamp.LampLight);
                bool found=false;
                if(data!=null)
                {
                    if(data.Length!=CityBreakableSection.LampsPerTile)return false;
                    foreach(var item in data)if(item.z>.5f&&(new Vector2(item.x-p.x,item.y-p.z)).sqrMagnitude<.001f)found=true;
                }
                return found==expected;
            }
            return false;
        }
#endif
        private void Count(Tile t,MeshFilter f,int sign){int i=Array.IndexOf(t.view.filters,f);bytes+=sign*t.view.sizes[i];t.view.sizes[i]=0;}

        private Material[] Materials(int set,int mask)
        {
            int key=set*64+mask;if(materialSets.TryGetValue(key,out var found))return found;
            var m=materials;
            Material[] all=set==5?new[]{lampPoolMaterial}:set==1?new[]{m.ground,m.pavement,m.grass,m.garden,m.water,m.landmark}:set==2||set==4?new[]{m.metal,m.trunk,m.leaves,m.lampGlow,m.markings,m.landmark}:new[]{m.city,m.landmark};
            var list=new List<Material>();for(int p=0;p<all.Length;p++)if((mask&1<<p)!=0)list.Add(all[p]);
            return materialSets[key]=list.ToArray();
        }

        private bool StepSkyline(Job j,int step)
        {
            var c=j.chunk;
            if(step==0)
            {
                // Tiles that show detail need their own switch, so a chunk merges again only when none does.
                if(!j.split&&AnyShown(c)){c.job=null;return false;}
                var root=new GameObject("Skyline");root.transform.SetParent(transform,false);root.transform.position=new Vector3(c.id.x,0,c.id.y)*(ChunkTiles*CityPack.TileSize);
                root.SetActive(false);j.fresh=new Chunk{id=c.id,root=root};
            }
            var f=j.fresh;
            if(j.split&&step<j.data.ranges.Count)
            {
                var r=j.data.ranges[step];
                if(r.indexEnd>r.index)
                {
                    var mesh=CityUpload.Slice(j.data.A,r,"Skyline");f.meshes.Add(mesh);f.parts[step]=Boxes(f.root.transform,mesh);
                    f.bytes+=(r.vertexEnd-r.vertex)*36L+(r.indexEnd-r.index)*2L;
                }
                return true;
            }
            if(!j.split&&j.data.A.indexCount>0){var mesh=CityUpload.Mesh(j.data.A,"Skyline");f.meshes.Add(mesh);Boxes(f.root.transform,mesh);f.bytes=j.data.A.v.n*36L+j.data.A.indexCount*(j.data.A.wide?4L:2L);}
            // Swap: new boxes on, old ones gone, all in this frame.
            j.fresh=null;FreeChunk(c);
            c.root=f.root;c.bytes=f.bytes;bytes+=f.bytes;c.meshes.AddRange(f.meshes);Array.Copy(f.parts,c.parts,c.parts.Length);c.split=j.split;c.ready=true;c.job=null;
            if(c.split)for(int i=0;i<c.parts.Length;i++)
            {
                if(!tiles.TryGetValue(new Vector2Int(c.id.x*ChunkTiles+i%ChunkTiles,c.id.y*ChunkTiles+i/ChunkTiles),out var t))continue;
                if(c.parts[i]!=null)c.parts[i].enabled=!t.shown;Reveal(t);
            }
            c.root.SetActive(true);return false;
        }
        private bool AnyShown(Chunk c)
        {
            for(int i=0;i<ChunkTiles*ChunkTiles;i++)if(tiles.TryGetValue(new Vector2Int(c.id.x*ChunkTiles+i%ChunkTiles,c.id.y*ChunkTiles+i/ChunkTiles),out var t)&&t.shown)return true;
            return false;
        }
        private MeshRenderer Boxes(Transform parent,Mesh mesh)
        {
            var go=new GameObject("Boxes");go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=Materials(0,1);r.shadowCastingMode=ShadowCastingMode.Off;r.lightProbeUsage=LightProbeUsage.Off;return r;
        }

        // Detail appears in the same frame in which its boxes vanish.
        private void Reveal(Tile t)
        {
            if(!t.detail||t.shown)return;
            MeshRenderer boxes=null;
            if(pack.HasSkyline(t.id.x,t.id.y))
            {
                if(!chunks.TryGetValue(ChunkOf(t.id),out var c)||!c.ready||!c.split)return; // comes back here when the chunk is split
                boxes=c.parts[Slot(t.id)];
            }
            t.view.visual.SetActive(true);t.shown=true;foreach(var section in t.sections)if(section)section.SetVisible(true);if(boxes!=null)boxes.enabled=false;
        }

        // ---- leaving -----------------------------------------------------------------------------------------------

        private void DropNear(Tile t)
        {
            SetSectionsNear(t,false);
            for(int i=t.sections.Count-1;i>=0;i--){var s=t.sections[i];if(s&&s.Type==CityBreakableSection.Kind.StreetLamp){s.gameObject.SetActive(false);CityBackdrop.Dispose(s.gameObject);t.sections.RemoveAt(i);}}
            for(int i=RoofTrim;i<=Props;i++)Empty(t,i);
            if(t.view.filters[FarTrees].sharedMesh!=null)t.view.renderers[FarTrees].enabled=true;
            var solid=t.view.collider.sharedMesh;t.view.collider.sharedMesh=null;if(solid!=null)CityBackdrop.Dispose(solid);
            bool told=t.near;t.bakingMesh=null;t.solid=false;t.near=false;LampVisibility(t);t.streetFixtures=0;t.audioSurface=null;t.roads=null;t.lamps=null;lampsChanged=true;
            if(told)Notify(()=>RoadsUnloaded?.Invoke(t.id));
        }
        private void Empty(Tile t,int layer)
        {
            var f=t.view.filters[layer];if(f.sharedMesh==null)return;Count(t,f,-1);var mesh=f.sharedMesh;f.sharedMesh=null;t.view.renderers[layer].enabled=false;CityBackdrop.Dispose(mesh);
        }
        private void Unload(Tile t)
        {
            lock(gate){Cancel(ref t.detailJob);Cancel(ref t.nearJob);}
            if(t.shown&&chunks.TryGetValue(ChunkOf(t.id),out var c)&&c.split){var boxes=c.parts[Slot(t.id)];if(boxes!=null)boxes.enabled=true;}
            if(t.view!=null)
            {
                foreach(var section in t.sections)if(section){section.SetNear(false);section.gameObject.SetActive(false);CityBackdrop.Dispose(section.gameObject);}
                t.sections.Clear();
                if(t.near)DropNear(t);
                t.bakingMesh=null;var solid=t.view.collider.sharedMesh;if(solid!=null){t.view.collider.sharedMesh=null;CityBackdrop.Dispose(solid);}
                for(int i=0;i<Layers;i++)Empty(t,i);
                t.view.renderers[LampPools].SetPropertyBlock(null);t.view.visual.SetActive(false);t.view.root.SetActive(false);if(views.Count<64)views.Push(t.view);else CityBackdrop.Dispose(t.view.root);t.view=null;
            }
            t.detail=t.shown=t.solid=false;tiles.Remove(t.id);
        }
        private void FreeChunk(Chunk c)
        {
            if(c.root!=null)CityBackdrop.Dispose(c.root);c.root=null;foreach(var m in c.meshes)CityBackdrop.Dispose(m);c.meshes.Clear();Array.Clear(c.parts,0,c.parts.Length);bytes-=c.bytes;c.bytes=0;c.ready=false;
        }
        private void DropChunk(Chunk c){lock(gate)Cancel(ref c.job);FreeChunk(c);chunks.Remove(c.id);}

        private void RefreshLamps()
        {
            lampsChanged=false;LampSpots.Clear();foreach(var t in tiles.Values)if(t.lamps!=null)foreach(var p in t.lamps)if(!CityBreakableSection.IsLampBroken(p))LampSpots.Add(p);
        }

        private TileView TakeView(Vector2Int id)
        {
            TileView v;
            if(views.Count>0)v=views.Pop();
            else
            {
                v=new TileView{root=new GameObject("City tile"),visual=new GameObject("Visual"),filters=new MeshFilter[Layers],renderers=new MeshRenderer[Layers]};
                v.root.transform.SetParent(transform,false);v.visual.transform.SetParent(v.root.transform,false);v.visual.SetActive(false);
                v.collider=v.root.AddComponent<MeshCollider>();
                for(int i=0;i<Layers;i++)
                {
                    var go=new GameObject("Layer");go.transform.SetParent(v.visual.transform,false);v.filters[i]=go.AddComponent<MeshFilter>();
                    var r=v.renderers[i]=go.AddComponent<MeshRenderer>();r.enabled=false;r.lightProbeUsage=LightProbeUsage.Off;
                }
            }
            // Recycled view must not carry another tile's broken lamp uniforms.
            v.renderers[LampPools].SetPropertyBlock(null);
            SetShadows(v);v.root.transform.position=new Vector3(id.x,0,id.y)*CityPack.TileSize;v.root.SetActive(true);return v;
        }
        private void SetShadows(TileView v)
        {
            for(int i=0;i<Layers;i++)v.renderers[i].shadowCastingMode=i==Buildings&&quality>0||i==Props&&quality>=2?ShadowCastingMode.On:ShadowCastingMode.Off;
        }
    }
}
