#ifndef TJBAKE_MOTION_INCLUDED
#define TJBAKE_MOTION_INCLUDED

struct MotionInput
{
    float3 positionOS : POSITION;
    float2 uv : TEXCOORD0;
    float4 indices : TEXCOORD3;
    float4 weights : TEXCOORD4;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct MotionOutput
{
    float4 positionCS : SV_POSITION;
    float4 current : TEXCOORD0;
    float4 previous : TEXCOORD1;
    float3 bind : TEXCOORD2;
    float2 uv : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

#if defined(_TJBAKE_MOTION_HISTORY) && defined(UNITY_DOTS_INSTANCING_ENABLED)
struct UnitDraw
{
    uint4 key;
    float4 x, y, z, animation, blend;
};
StructuredBuffer<UnitDraw> _UnitLastDraw;
uint _UnitLastMask;

float3 PreviousPosition(MotionInput v, float3 fallback)
{
    uint id = UNITY_ACCESS_DOTS_INSTANCED_PROP(uint, _UnitMotionId);
    if (id == 0) return fallback;
    // Match FigureMotion's bounded search. A missing or teleported wearer keeps only camera motion.
    [loop] for (uint probe = 0; probe < 8; probe++)
    {
        UnitDraw last = _UnitLastDraw[(id * 2654435761u + probe) & _UnitLastMask];
        if (last.key.x == 0) break;
        if (last.key.x != id) continue;
        float3 delta = float3(last.x.w, last.y.w, last.z.w) - GetObjectToWorldMatrix()._m03_m13_m23;
        if (dot(delta, delta) > 4.0) break;
        float3 p = v.positionOS, n = float3(0, 1, 0), t = float3(1, 0, 0);
        TJBakePose(v.indices, v.weights, last.animation, last.blend, p, n, t);
        return mul(float3x4(last.x, last.y, last.z), float4(p, 1));
    }
    return fallback;
}
#endif

MotionOutput MotionVertex(MotionInput v)
{
    UNITY_SETUP_INSTANCE_ID(v);
    MotionOutput o = (MotionOutput)0;
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 p = v.positionOS, n = float3(0, 1, 0), t = float3(1, 0, 0);
    TJBakeSkin(v.indices, v.weights, p, n, t);
    float3 current = TransformObjectToWorld(p);
    float3 previous = current;
    #if defined(_TJBAKE_MOTION_HISTORY) && defined(UNITY_DOTS_INSTANCING_ENABLED)
        previous = PreviousPosition(v, current);
    #endif
    o.positionCS = TransformWorldToHClip(current);
    o.current = mul(_NonJitteredViewProjMatrix, float4(current, 1));
    o.previous = mul(_PrevViewProjMatrix, float4(previous, 1));
    o.bind = v.positionOS;
    o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
    return o;
}

float4 MotionFragment(MotionOutput input) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    TJBakeVanish(input.bind);
    #if defined(_ALPHATEST_ON)
        Alpha(SampleAlbedoAlpha(input.uv, TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap)).a, _BaseColor, _Cutoff);
    #endif
    if (input.previous.w <= 0.0001) discard;
    return float4(CalcNdcMotionVectorFromCsPositions(input.current, input.previous), 0, 0);
}

#endif
