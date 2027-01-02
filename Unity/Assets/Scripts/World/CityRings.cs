using UnityEngine;

namespace OverPeak.World
{
    // Which tiles are needed. Pure functions so that flights can be simulated without the engine.
    public struct CityRings
    {
        public float near;   // detail, props and colliders in every direction
        public float far;    // detail in front of the camera
        public float back;   // detail behind the camera
        public float sky;    // skyline boxes
        public float lead,detailLead; // predictive look-ahead by selected tier
        public const float LeadSeconds=3f; // the near ring also covers where the hero will be by then
        public const float Hold=130f;      // tiles leave this much later than they enter, so borders do not flicker

        public static CityRings For(int quality)=>quality<=0
            ?new CityRings{near=230,far=850,back=420,sky=4500,lead=3,detailLead=1.5f}
            :quality==1?new CityRings{near=320,far=1250,back=600,sky=6000,lead=3,detailLead=1.5f}
            :quality==2?new CityRings{near=400,far=1600,back=800,sky=7200,lead=3,detailLead=1.5f}
            :new CityRings{near=600,far=2600,back=2600,sky=12500,lead=6,detailLead=4};

        // Horizontal distance from a point to a square of tiles.
        public static float Distance(int tx,int tz,int size,float x,float z)
        {
            float s=size*CityPack.TileSize,x0=tx*CityPack.TileSize,z0=tz*CityPack.TileSize;
            float dx=Mathf.Max(x0-x,Mathf.Max(0,x-x0-s)),dz=Mathf.Max(z0-z,Mathf.Max(0,z-z0-s));return Mathf.Sqrt(dx*dx+dz*dz);
        }
        // Distance from the tile to the path the hero is about to fly.
        public static float PathDistance(int tx,int tz,Vector3 hero,Vector3 velocity,float lead=LeadSeconds)
        {
            float best=float.MaxValue;
            for(int i=0;i<=5;i++){float t=lead*i/5;best=Mathf.Min(best,Distance(tx,tz,1,hero.x+velocity.x*t,hero.z+velocity.z*t));}
            return best;
        }
        // A wide wedge whose tip lies behind the camera, so that it contains every tile the screen can show.
        // Looking steeply up or down counts as looking everywhere.
        public static bool InView(int tx,int tz,Vector3 camera,Vector3 forward)
        {
            float l=Mathf.Sqrt(forward.x*forward.x+forward.z*forward.z);if(l<.4f)return true;
            float fx=forward.x/l,fz=forward.z/l,x=(tx+.5f)*CityPack.TileSize-camera.x+fx*600,z=(tz+.5f)*CityPack.TileSize-camera.z+fz*600;
            return x*fx+z*fz>.57f*Mathf.Sqrt(x*x+z*z);
        }
        public bool WantNear(int tx,int tz,Vector3 hero,Vector3 velocity,bool have)=>PathDistance(tx,tz,hero,velocity,lead)<near+(have?Hold:0);
        public bool WantDetail(int tx,int tz,Vector3 camera,Vector3 forward,Vector3 velocity,bool have)
        {
            float d=Mathf.Min(Distance(tx,tz,1,camera.x,camera.z),Distance(tx,tz,1,camera.x+velocity.x*detailLead,camera.z+velocity.z*detailLead))-(have?Hold:0);
            return d<back||d<far&&InView(tx,tz,camera,forward);
        }
    }
}
