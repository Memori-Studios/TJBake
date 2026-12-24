#ifndef TJBAKE_INPUT_INCLUDED
#define TJBAKE_INPUT_INCLUDED

// Material inputs for the TJBake unit shader. Replaces URP's LitInput so the animation state can live in the one
// metadata block Unity feeds per instance (MaterialPropertyMetadata); the pass bodies are URP's own.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

// URP 17.6's LitForwardPass includes LitInput itself; this file replaces it, so LitInput's guard keeps it out.
#define UNIVERSAL_LIT_INPUT_INCLUDED
// URP 17.6's SurfaceType.hlsl would redeclare _Surface; its guard keeps it out and the overload below stands in.
#define UNIVERSAL_SURFACE_TYPE_TRANSPARENT_INCLUDED

CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    half4 _BaseColor;
    half4 _EmissionColor;
    half _Cutoff;
    half _Smoothness;
    half _Metallic;
    half _BumpScale;
    half _Surface;
    // (rowA, rowB, lerp, enabled) and (rowA, rowB, lerp, weight of the previous clip). Zero means bind pose.
    float4 _GpuAnimCur;
    float4 _GpuAnimPrev;
    half4 _BloodColor;
    half _BloodTiling;
    half _BloodGloss;
    // (blood 0..1, seed u, seed v, stone 0..1), per instance.
    float4 _UnitBlood;
    // 0..1, per instance: how far toward flat white a struck unit is drawn, or how far it is lifted (_UnitHitLift).
    float _UnitFlash;
    // (r, g, b, strength 0..1), per instance, linear: the colour a unit is cast toward. Strength 0 leaves it as it is.
    // Strength -1..0 on a material with _TJBAKE_VANISH dissolves it instead, edged in the colour (TJBakeVanish).
    float4 _UnitTint;
    // (r, g, b, width), per instance, linear: the outline's colour, and its width in thousandths of the distance from
    // the camera. Width 0 draws no outline. Width below 0 marks a still body, a corpse: no outline, rim or floor.
    float4 _UnitOutline;
    // 0..1, per instance: how strongly a foil unit's rainbow sheen shows. 0 draws none.
    float _UnitFoil;
    // Bit flags, per instance: the host's outline states this instance is in. 0 draws it in no OutlineDepth pass.
    float _UnitOutlineLayers;
CBUFFER_END

TEXTURE2D(_BloodMask);
SAMPLER(sampler_BloodMask);
// Global, set by the host's Blood setting: 1 hides every stain. Unset reads 0, so a host that never sets it keeps blood.
float _UnitBloodOff;

// Globals set by the host's look so units read against the ground. Unset they read 0: no rim, no floor, real shadows.
// (r, g, b, power), linear: the rim's colour, and how tight it hugs the silhouette.
float4 _UnitRimColor;
// (strength near, strength far, near metres, far metres): the rim grows from the near strength to the far one.
float4 _UnitRimShape;
// A soft least luminance, linear and before post, for a unit's lit colour. It keeps the unit's own hue.
float _UnitBodyFloor;
// 1 casts no shadow, for a host that draws its own blob under each unit.
float _UnitShadowOff;
// Global, set by the host before each OutlineDepth draw: the one state bit that draw collects.
float _UnitOutlineDrawLayer;
// Global, set by the host to draw a hit flash as a lift instead of a wash to white: (lift, edge, finishing edge, ceiling).
// Lift is the luminance a struck unit adds in its own hue, lit from the viewer; edge and finishing edge are the white
// rim's strength on a living unit and on a still body (a kill); ceiling is the luminance, linear, the lift stops at
// (0: none). All zero keeps the wash.
float4 _UnitHitLift;

#ifdef UNITY_DOTS_INSTANCING_ENABLED
    UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
        UNITY_DOTS_INSTANCED_PROP(uint, _UnitMotionId)
        UNITY_DOTS_INSTANCED_PROP(float4, _GpuAnimCur)
        UNITY_DOTS_INSTANCED_PROP(float4, _GpuAnimPrev)
        UNITY_DOTS_INSTANCED_PROP(float4, _UnitBlood)
        UNITY_DOTS_INSTANCED_PROP(float, _UnitFlash)
        UNITY_DOTS_INSTANCED_PROP(float4, _UnitTint)
        UNITY_DOTS_INSTANCED_PROP(float4, _UnitOutline)
        UNITY_DOTS_INSTANCED_PROP(float, _UnitFoil)
        UNITY_DOTS_INSTANCED_PROP(float, _UnitOutlineLayers)
    UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
    #define TJBAKE_CUR   UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _GpuAnimCur)
    #define TJBAKE_PREV  UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _GpuAnimPrev)
    #define TJBAKE_BLOOD UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _UnitBlood)
    #define TJBAKE_FLASH UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _UnitFlash)
    #define TJBAKE_TINT  UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _UnitTint)
    #define TJBAKE_OUTLINE UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _UnitOutline)
    #define TJBAKE_FOIL  UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _UnitFoil)
    #define TJBAKE_OUTLINE_LAYERS UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _UnitOutlineLayers)
#else
    #define TJBAKE_CUR   _GpuAnimCur
    #define TJBAKE_PREV  _GpuAnimPrev
    #define TJBAKE_BLOOD _UnitBlood
    #define TJBAKE_FLASH _UnitFlash
    #define TJBAKE_TINT  _UnitTint
    #define TJBAKE_OUTLINE _UnitOutline
    #define TJBAKE_FOIL  _UnitFoil
    #define TJBAKE_OUTLINE_LAYERS _UnitOutlineLayers
#endif

// URP 17.6's forward pass asks without an argument; 17.3's passed _Surface, so both read the material's surface type.
inline bool IsSurfaceTypeTransparent()
{
    return IsSurfaceTypeTransparent(_Surface);
}

inline void InitializeStandardLitSurfaceData(float2 uv, out SurfaceData outSurfaceData)
{
    half4 albedoAlpha = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap));
    outSurfaceData.alpha = Alpha(albedoAlpha.a, _BaseColor, _Cutoff);
    outSurfaceData.albedo = albedoAlpha.rgb * _BaseColor.rgb;
#if defined(_ALPHAPREMULTIPLY_ON)
    outSurfaceData.albedo *= outSurfaceData.alpha;
#endif
    outSurfaceData.metallic = _Metallic;
    outSurfaceData.specular = half3(0.0h, 0.0h, 0.0h);
    outSurfaceData.smoothness = _Smoothness;
    outSurfaceData.normalTS = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
    outSurfaceData.occlusion = 1.0h;
    outSurfaceData.emission = SampleEmission(uv, _EmissionColor.rgb, TEXTURE2D_ARGS(_EmissionMap, sampler_EmissionMap));
    outSurfaceData.clearCoatMask = 0.0h;
    outSurfaceData.clearCoatSmoothness = 0.0h;
}

// Stains the surface with this instance's blood. The mask is projected in bind-pose model space, not UV space: unit
// textures are palette atlases where a whole colour region shares one UV spot, so a UV mask would stain regions whole.
void TJBakeApplyBlood(float3 bindPosOS, float3 bindNormalOS, inout SurfaceData surfaceData)
{
    float4 blood = TJBAKE_BLOOD;
    UNITY_BRANCH
    if (blood.x > 0.0 && _BloodColor.a > 0.0 && _UnitBloodOff < 0.5)
    {
        float3 p = bindPosOS * _BloodTiling + blood.yzy;
        // Triplanar, sharpened so one projection owns each face and the three samples do not average the peaks away.
        float3 w = pow(abs(bindNormalOS) + 1e-4, 4.0);
        w /= w.x + w.y + w.z;
        half mask = SAMPLE_TEXTURE2D(_BloodMask, sampler_BloodMask, p.zy).r * w.x
                  + SAMPLE_TEXTURE2D(_BloodMask, sampler_BloodMask, p.xz).r * w.y
                  + SAMPLE_TEXTURE2D(_BloodMask, sampler_BloodMask, p.xy).r * w.z;
        // The stain grows out of the mask's brightest spots as the amount rises. The threshold runs from 0.55 (first
        // specks) down to 0.15 (about half the body); the mask's grain stays below 0.13 so a full unit is never solid.
        half threshold = 0.55 - 0.4 * blood.x;
        half stain = smoothstep(threshold, threshold + 0.1, mask) * _BloodColor.a;
        surfaceData.albedo = lerp(surfaceData.albedo, _BloodColor.rgb, stain);
        surfaceData.smoothness = lerp(surfaceData.smoothness, _BloodGloss, stain);
    }
}

// Turns this instance to grey stone by its stone amount: the colour goes, the albedo's light and dark stay as carving.
void TJBakeApplyStone(inout SurfaceData surfaceData)
{
    half stone = TJBAKE_BLOOD.w;
    UNITY_BRANCH
    if (stone > 0.0)
    {
        half grey = dot(surfaceData.albedo, half3(0.299, 0.587, 0.114));
        half3 rock = (0.2 + 0.7 * grey) * half3(1.0, 0.97, 0.91);
        surfaceData.albedo = lerp(surfaceData.albedo, rock, stone);
        surfaceData.smoothness = lerp(surfaceData.smoothness, 0.1, stone);
        surfaceData.metallic = lerp(surfaceData.metallic, 0.0, stone);
    }
}

// The foil's look. Distances are world metres from the model's origin.
static const float FoilBandsPerMetre = 1.2;
static const float FoilDriftPerSecond = 0.12;
static const float FoilGlintSeconds = 3.0;
static const float FoilGlintMetres = 2.5;
// How far the bands push the albedo's colour each way, face on and at a grazing angle.
static const half FoilTintFacing = 0.3h;
static const half FoilTintEdge = 0.45h;
static const half FoilGlow = 0.05h;
static const half FoilGlintGlow = 0.6h;

// The hue wheel at h, 0 to 1: red, green, blue and back to red.
half3 TJBakeHue(half h)
{
    return saturate(abs(frac(h + half3(0.0h, 2.0h / 3.0h, 1.0h / 3.0h)) * 6.0h - 3.0h) - 1.0h);
}

// Lays a trading-card foil over this instance by its foil amount: rainbow bands that slide with time and with the angle
// the surface is seen at, and a glint that climbs the model every few seconds. The bands tint the albedo, as the UI
// foil multiplies what is under it, so the unit's own colours and markings still read; they grow toward the silhouette.
// A little of the rainbow is emitted so dark parts shimmer too. Stone dulls it.
void TJBakeApplyFoil(float3 positionWS, half3 normalWS, half3 viewDirectionWS, inout SurfaceData surfaceData)
{
    half foil = TJBAKE_FOIL;
    UNITY_BRANCH
    if (foil > 0.0)
    {
        foil *= 1.0h - saturate((half)TJBAKE_BLOOD.w);
        // Measured from the model's own origin, so the bands sit on the body and squad mates do not share one pattern.
        float3 origin = GetObjectToWorldMatrix()._m03_m13_m23;
        float3 local = positionWS - origin;
        half facing = saturate(dot(normalWS, viewDirectionWS));
        // frac keeps the time small so a long battle does not lose precision.
        float phase = dot(local, float3(0.45, 0.8, 0.3)) * FoilBandsPerMetre + facing * 0.35 + frac(_Time.y * FoilDriftPerSecond);
        half3 rainbow = TJBakeHue((half)frac(phase));

        float seed = frac(dot(origin.xz, float2(0.1373, 0.2917)));
        float height = local.y - (frac(_Time.y / FoilGlintSeconds + seed) * 1.6 - 0.3) * FoilGlintMetres;
        half glint = exp(-height * height / 0.025);

        half push = lerp(FoilTintEdge, FoilTintFacing, facing) * foil;
        surfaceData.albedo = saturate(surfaceData.albedo * (1.0h + (rainbow * 2.0h - 1.0h) * push));
        // The glint takes the band's colour, so it never reads as the white of a hit flash.
        surfaceData.emission += rainbow * ((FoilGlow + glint * FoilGlintGlow) * foil);
    }
}

// Cells of the vanish's noise per bind-pose metre, and the share of its range a kept pixel's edge colour fades over.
static const float VanishCellsPerMetre = 7.0;
static const half VanishEdge = 0.12h;

// A hash of a lattice point, 0 to 1.
float TJBakeHash(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

// Two octaves of value noise, 0 to 1, in bind-pose space, so the holes sit still on the body in every pose.
float TJBakeVanishNoise(float3 bindPosOS)
{
    float total = 0.0;
    float weight = 0.65;
    float3 p = bindPosOS * VanishCellsPerMetre;
    [unroll] for (int octave = 0; octave < 2; octave++)
    {
        float3 i = floor(p);
        float3 f = frac(p);
        f = f * f * (3.0 - 2.0 * f);
        float x00 = lerp(TJBakeHash(i), TJBakeHash(i + float3(1, 0, 0)), f.x);
        float x10 = lerp(TJBakeHash(i + float3(0, 1, 0)), TJBakeHash(i + float3(1, 1, 0)), f.x);
        float x01 = lerp(TJBakeHash(i + float3(0, 0, 1)), TJBakeHash(i + float3(1, 0, 1)), f.x);
        float x11 = lerp(TJBakeHash(i + float3(0, 1, 1)), TJBakeHash(i + float3(1, 1, 1)), f.x);
        total += lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z) * weight;
        weight = 0.35;
        p *= 2.7;
    }
    return total;
}

// Dissolves this instance by its vanish amount, which a negative tint strength carries (-1 is all gone): the parts its noise
// puts lowest go first. Returns how near the cut a kept pixel is, 0 to 1, for TJBakeApplyVanishEdge. Only a material with
// _TJBAKE_VANISH can clip, so every other figure keeps its early depth test.
half TJBakeVanish(float3 bindPosOS)
{
#if defined(_TJBAKE_VANISH)
    half amount = saturate(-(half)TJBAKE_TINT.a);
    UNITY_BRANCH
    if (amount > 0.0h)
    {
        // Stretched past 1 so the last pixel is gone at full, and below 0 so the first goes at once.
        half cut = amount * (1.0h + VanishEdge) - VanishEdge * 0.5h;
        half n = (half)TJBakeVanishNoise(bindPosOS);
        clip(n - cut);
        return 1.0h - saturate((n - cut) / VanishEdge);
    }
#endif
    return 0.0h;
}

// Darkens a vanishing pixel toward the tint's colour by how near the cut it is, so the holes read as burnt edges.
void TJBakeApplyVanishEdge(half edge, inout SurfaceData surfaceData)
{
    UNITY_BRANCH
    if (edge > 0.0h)
    {
        surfaceData.albedo = lerp(surfaceData.albedo, (half3)TJBAKE_TINT.rgb, edge);
        surfaceData.emission *= 1.0h - edge;
    }
}

// Casts this instance toward its tint colour by the tint's strength. Only the albedo changes, so light and shade stay. A
// negative strength casts nothing: it is a vanish (TJBakeVanish).
void TJBakeApplyTint(inout SurfaceData surfaceData)
{
    half4 tint = TJBAKE_TINT;
    UNITY_BRANCH
    if (tint.a > 0.0)
    {
        surfaceData.albedo = lerp(surfaceData.albedo, tint.rgb, saturate(tint.a));
    }
}

// Whether the host draws a hit flash as a lift (TJBakeApplyHitLift) instead of a wash to white.
bool TJBakeHitLiftOn()
{
    return any(_UnitHitLift != 0.0);
}

// Washes this instance toward white by its flash amount. The white is emitted, so it reads in shade and at night too.
// A host that sets _UnitHitLift gets the lift instead.
void TJBakeApplyFlash(inout SurfaceData surfaceData)
{
    half flash = TJBAKE_FLASH;
    UNITY_BRANCH
    if (flash > 0.0 && !TJBakeHitLiftOn())
    {
        surfaceData.albedo = lerp(surfaceData.albedo, half3(1.0, 1.0, 1.0), flash);
        surfaceData.emission = lerp(surfaceData.emission, half3(1.0, 1.0, 1.0), flash);
    }
}

// Lifts a dark body toward the look's floor in its own hue, then adds a rim that grows with distance. The rim takes the unit's
// tint as the tint takes the body, and fades as the hit flash rises, so a wind-up, a status and a hit still read first.
void TJBakeApplyReadability(float3 positionWS, half3 normalWS, half3 viewDirectionWS, half3 albedo, inout half3 color)
{
    UNITY_BRANCH
    if (TJBAKE_OUTLINE.w < 0.0) return;
    // Rec. 709 luminance weights, as Core RP's Luminance, which not every pass includes.
    const half3 weights = half3(0.2126729h, 0.7151522h, 0.0721750h);
    half3 hue = albedo / max(dot(albedo, weights), 0.01h);
    // A soft floor: far above it nothing changes, at black it gives the floor, and shading between keeps its steps.
    half luminance = max(dot(color, weights), 0.0h);
    half floorLuminance = (half)_UnitBodyFloor;
    color += hue * (sqrt(luminance * luminance + floorLuminance * floorLuminance) - luminance);

    float4 shape = _UnitRimShape;
    UNITY_BRANCH
    if (shape.x > 0.0 || shape.y > 0.0)
    {
        float distance = length(GetCameraPositionWS() - positionWS);
        half strength = lerp(shape.x, shape.y, saturate((distance - shape.z) / max(shape.w - shape.z, 0.001)));
        half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirectionWS)), max((half)_UnitRimColor.w, 0.5h));
        half4 tint = TJBAKE_TINT;
        half3 rim = lerp((half3)_UnitRimColor.rgb, (half3)tint.rgb, saturate((half)tint.a));
        color += rim * (fresnel * strength * (1.0h - saturate((half)TJBAKE_FLASH)));
    }
}

// Lifts a struck unit by its flash amount in its own colours, lit from the viewer so its shading, tint and marks stay, and
// edges it in white, more strongly on a still body (a kill). Only the added light stops at the ceiling, so a unit already
// brighter keeps its colour and repeated hits never hold a crowd at flat white. Does nothing while _UnitHitLift is unset.
void TJBakeApplyHitLift(half3 normalWS, half3 viewDirectionWS, half3 albedo, inout half3 color)
{
    float flash = saturate(TJBAKE_FLASH);
    UNITY_BRANCH
    if (flash <= 0.0 || !TJBakeHitLiftOn()) return;
    float4 lift = _UnitHitLift;
    // Rec. 709 luminance weights, as in TJBakeApplyReadability.
    const float3 weights = float3(0.2126729, 0.7151522, 0.0721750);
    float facing = saturate(dot(normalWS, viewDirectionWS));
    float rim = (1.0 - facing) * (1.0 - facing) * (1.0 - facing);
    float edge = TJBAKE_OUTLINE.w < 0.0 ? lift.z : lift.y;
    // Its own colour brought up toward full luminance, so a dark body lifts in its hue; darker detail keeps its steps.
    float3 hue = albedo / max(dot(albedo, weights), 0.1);
    float3 added = hue * (lift.x * flash * (0.35 + 0.65 * facing)) + rim * edge * flash;
    float before = dot(color, weights);
    float gain = dot(added, weights);
    float room = lift.w > 0.0 ? max(lift.w - before, 0.0) : gain;
    color += (half3)(added * (gain > room ? room / max(gain, 1e-4) : 1.0));
}

#endif
