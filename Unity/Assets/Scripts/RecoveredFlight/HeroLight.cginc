// Hands Unity's lights, sky and reflections to HeroCore.
#ifndef HERO_LIGHT
#define HERO_LIGHT
#include "UnityPBSLighting.cginc"
#include "HeroCore.cginc"
float _CityNight;

// Way: world normal of the cape, strand direction of the hair.
struct HeroOutput { half3 Albedo; float3 Normal; half3 Emission; half Alpha; half Smoothness; half Occlusion; half Hair; half2 Slope; float3 Way; };

void HeroFill(HeroSurf s, inout HeroOutput o) { o.Albedo = s.albedo; o.Smoothness = s.smooth_; o.Occlusion = s.occ; o.Hair = s.hair; o.Slope = s.nrm; o.Alpha = 1; }
HeroSurf HeroRead(HeroOutput o) { HeroSurf s; s.albedo = o.Albedo; s.smooth_ = o.Smoothness; s.occ = o.Occlusion; s.hair = o.Hair; s.nrm = o.Slope; return s; }
// The sun before shadows. Street lamps come in passes of their own, where only the faded light is known.
float3 HeroRaw(UnityGI gi)
{
 #if defined(UNITY_PASS_FORWARDBASE)
    return _LightColor0.rgb;
 #else
    return gi.light.color;
 #endif
}
void HeroGI(float3 N, half smoothness, UnityGIInput data, inout UnityGI gi)
{
    Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(smoothness, data.worldViewDir, N, half3(0, 0, 0));
    gi = UnityGlobalIllumination(data, 1, N, g);
    gi.indirect.diffuse *= lerp(1.5, 2.6, _CityNight); // a dark suit in the shade still has to be read from the chase camera
}

half4 LightingHeroSkin(HeroOutput s, half3 viewDir, UnityGI gi) { return half4(HeroSkinLit(HeroRead(s), s.Normal, viewDir, gi.light.dir, gi.light.color, HeroRaw(gi), gi.indirect.diffuse, gi.indirect.specular), 1); }
void LightingHeroSkin_GI(HeroOutput s, UnityGIInput data, inout UnityGI gi) { HeroGI(s.Normal, s.Smoothness, data, gi); }

half4 LightingHeroEye(HeroOutput s, half3 viewDir, UnityGI gi) { return half4(HeroEyeLit(HeroRead(s), normalize(s.Normal), viewDir, gi.light.dir, gi.light.color, gi.indirect.diffuse, gi.indirect.specular), 1); }
void LightingHeroEye_GI(HeroOutput s, UnityGIInput data, inout UnityGI gi) { HeroGI(normalize(s.Normal), s.Smoothness, data, gi); }

half4 LightingHeroHair(HeroOutput s, half3 viewDir, UnityGI gi) { return half4(HeroHairLit(HeroRead(s), normalize(s.Normal), normalize(s.Way), viewDir, gi.light.dir, gi.light.color, gi.indirect.diffuse, gi.indirect.specular), s.Alpha); }
void LightingHeroHair_GI(HeroOutput s, UnityGIInput data, inout UnityGI gi) { HeroGI(normalize(s.Normal), s.Smoothness, data, gi); }

half4 LightingHeroSuit(HeroOutput s, half3 viewDir, UnityGI gi) { return half4(HeroSuitLit(HeroRead(s), s.Normal, viewDir, gi.light.dir, gi.light.color, gi.indirect.diffuse, gi.indirect.specular, _CityNight), 1); }
void LightingHeroSuit_GI(HeroOutput s, UnityGIInput data, inout UnityGI gi) { HeroGI(s.Normal, s.Smoothness, data, gi); }

half4 LightingHeroCape(HeroOutput s, half3 viewDir, UnityGI gi) { return half4(HeroCapeLit(HeroRead(s), s.Way, viewDir, gi.light.dir, gi.light.color, HeroRaw(gi), gi.indirect.diffuse, gi.indirect.specular, _CityNight), 1); }
void LightingHeroCape_GI(HeroOutput s, UnityGIInput data, inout UnityGI gi) { HeroGI(s.Way, s.Smoothness, data, gi); }
#endif
