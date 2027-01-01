using UnityEngine;

namespace OverPeak.World
{
    // `landmark` is the plain vertex-colour material; it also draws concrete, cornices, roof tanks and parked cars.
    public sealed class CityMaterials
    {
        public Material city,ground,pavement,grass,garden,water,markings,trunk,leaves,metal,lampGlow,landmark,land;

        // The ground is a stack of sheets a few centimetres apart, far less than the depth buffer resolves beyond a few
        // hundred metres, so the lower sheets are pushed back: land, then asphalt, then pavement, then everything else.
        internal void StackGround()
        {
            void Push(Material m,float offset){if(m!=null&&m.HasProperty("_Offset"))m.SetFloat("_Offset",offset);}
            Push(land,3);Push(ground,2);Push(pavement,1);Push(markings,-1);
        }
    }
}
