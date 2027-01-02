using UnityEngine;

// Authored NYC atmosphere zones inspired by the recovered original zoning categories, not Prism coordinates.
// Centers are approximate geographic areas; no real businesses or venue-specific NPC claims.
public static class CityDistricts
{
    public enum Kind { Neighborhood, Midtown, Luxury, Civic, Campus, Park, Waterfront, Industrial, Beach }
    public static Vector2 Map(float lat,float lon)=>new Vector2((lon+73.9855f)*(111320f*Mathf.Cos(40.758f*Mathf.Deg2Rad)),(lat-40.758f)*110540f);
    sealed class Zone
    {
        public readonly Vector2 center;public readonly float radius;public readonly Kind kind;
        public Zone(float lat,float lon,float r,Kind k){center=Map(lat,lon);radius=r;kind=k;}
    }
    static readonly Zone[] zones={
        new Zone(40.5738f,-73.9784f,1400,Kind.Beach), new Zone(40.5834f,-73.8178f,1250,Kind.Beach),
        new Zone(40.7128f,-74.0060f,500,Kind.Civic),
        new Zone(40.8075f,-73.9626f,750,Kind.Campus),new Zone(40.7293f,-73.9965f,550,Kind.Campus),
        new Zone(40.7829f,-73.9654f,950,Kind.Park),new Zone(40.6539f,-73.9690f,1000,Kind.Park),
        new Zone(40.7631f,-73.9730f,600,Kind.Luxury),new Zone(40.7074f,-74.0108f,420,Kind.Luxury),
        new Zone(40.675f,-74.009f,1300,Kind.Industrial),new Zone(40.813f,-73.886f,1200,Kind.Industrial),new Zone(40.742f,-73.944f,950,Kind.Industrial),
        new Zone(40.7013f,-74.0170f,500,Kind.Waterfront),new Zone(40.7424f,-74.0108f,460,Kind.Waterfront),
        new Zone(40.7682f,-73.9975f,550,Kind.Waterfront),new Zone(40.7004f,-73.9950f,500,Kind.Waterfront),
        new Zone(40.7516f,-73.9625f,500,Kind.Waterfront),
        new Zone(40.7590f,-73.9851f,1050,Kind.Midtown)
    };
    public static Kind Classify(Vector3 p)
    {
        var xy=new Vector2(p.x,p.z);foreach(var z in zones)if((xy-z.center).sqrMagnitude<=z.radius*z.radius)return z.kind;
        return Kind.Neighborhood;
    }
    // A preference, not an exact restriction; traffic still traverses the existing city graph.
    public static float VehiclePreference(Kind zone,string model,bool trailer)
    {
        string n=model??"";bool truck=n.Contains("Truck")||n.Contains("Van")||n.Contains("Furgone"),premium=n.Contains("Flux")||n.Contains("Ponziac")||n.Contains("Krish")||n.Contains("BlackSedan")||n.Contains("Corsa")||n.Contains("Falco")||n.Contains("Strale")||n.Contains("Rocca"),taxi=n.Contains("Taxi"), compact=n.Contains("Kooper")||n.Contains("Panda")||n.Contains("Compact")||n.Contains("Livia"),police=n.Contains("Police");
        if(trailer)return zone==Kind.Industrial?4:zone==Kind.Waterfront?2:.15f;
        if(zone==Kind.Industrial)return truck?3:premium?.65f:1;
        if(zone==Kind.Luxury)return premium?3:truck?.45f:1;
        if(zone==Kind.Civic)return police?2.5f:truck?.65f:1;
        if(zone==Kind.Midtown)return taxi?3:truck?.55f:1;
        if(zone==Kind.Campus||zone==Kind.Park)return compact?2:truck?.4f:1;
        if(zone==Kind.Waterfront||zone==Kind.Beach)return truck?1.4f:1;
        return 1;
    }
    public static float PedestrianDensity(Kind kind)
    {
        switch(kind){case Kind.Midtown:return 1.3f;case Kind.Campus:return 1.2f;case Kind.Park:return 1.1f;case Kind.Waterfront:return .8f;case Kind.Industrial:return .45f;case Kind.Beach:return .95f;default:return 1;}
    }
}
