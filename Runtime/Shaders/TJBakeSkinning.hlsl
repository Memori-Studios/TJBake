#ifndef TJBAKE_SKINNING_INCLUDED
#define TJBAKE_SKINNING_INCLUDED

// GPU skinning from a bone matrix texture: 3 texels per bone per row (one row per frame), RGBAHalf, point sampled.
// With _TJBAKE_PACKED_BONES the texture is the loader's packed one, 2 texels per bone (TJBakeBonePacking).
// The per-instance state macros TJBAKE_CUR and TJBAKE_PREV come from TJBakeInput.hlsl.
// Bone indices ride in TEXCOORD3, weights in TEXCOORD4, four influences.

TEXTURE2D(_BoneTex);

#ifdef _TJBAKE_PACKED_BONES
// A rotation quaternion of any length, then the translation with a uniform scale in w. Each bone becomes its matrix
// before any blend, so frames, bones and clips blend exactly as the matrix path blends them.
float3x4 TJBakeLoadBone(int bone, int row)
{
    int x = bone * 2;
    float4 q = LOAD_TEXTURE2D(_BoneTex, int2(x, row));
    float4 ts = LOAD_TEXTURE2D(_BoneTex, int2(x + 1, row));
    float3 q2 = q.xyz * 2.0;
    float3 sq = q.xyz * q2;        // 2xx, 2yy, 2zz
    float3 pair = q.xyz * q2.yzx;  // 2xy, 2yz, 2zx
    float3 wq = q.w * q2;          // 2wx, 2wy, 2wz
    // Dividing by the squared length stands in for normalizing the quaternion, whose halves are rounded.
    float lengthSq = dot(q, q);
    float scale = ts.w / lengthSq;
    float3 r0 = float3(lengthSq - sq.y - sq.z, pair.x - wq.z, pair.z + wq.y);
    float3 r1 = float3(pair.x + wq.z, lengthSq - sq.x - sq.z, pair.y - wq.x);
    float3 r2 = float3(pair.z - wq.y, pair.y + wq.x, lengthSq - sq.x - sq.y);
    return float3x4(float4(r0 * scale, ts.x), float4(r1 * scale, ts.y), float4(r2 * scale, ts.z));
}
#else
float3x4 TJBakeLoadBone(int bone, int row)
{
    int x = bone * 3;
    float4 r0 = LOAD_TEXTURE2D(_BoneTex, int2(x, row));
    float4 r1 = LOAD_TEXTURE2D(_BoneTex, int2(x + 1, row));
    float4 r2 = LOAD_TEXTURE2D(_BoneTex, int2(x + 2, row));
    return float3x4(r0, r1, r2);
}
#endif

float3x4 TJBakeSkinMatrix(float4 boneIndices, float4 boneWeights, float4 state)
{
    float3x4 m = (float3x4)0;
    int rowA = (int)state.x;
    int rowB = (int)state.y;
    [unroll]
    for (int i = 0; i < 4; i++)
    {
        float w = boneWeights[i];
        if (w > 0.0)
        {
            int bone = (int)(boneIndices[i] + 0.5);
            float3x4 a = TJBakeLoadBone(bone, rowA);
            float3x4 b = TJBakeLoadBone(bone, rowB);
            m += w * lerp(a, b, state.z);
        }
    }
    return m;
}

// Moves a bind-pose vertex into the pose of this frame. A disabled state leaves the bind pose untouched.
void TJBakePose(float4 boneIndices, float4 boneWeights, float4 cur, float4 prev, inout float3 positionOS, inout float3 normalOS, inout float3 tangentOS)
{
    if (cur.w <= 0.0) return;
    float3x4 m = TJBakeSkinMatrix(boneIndices, boneWeights, cur);
    if (prev.w > 0.001)
    {
        float3x4 p = TJBakeSkinMatrix(boneIndices, boneWeights, prev);
        m = lerp(m, p, saturate(prev.w));
    }
    positionOS = mul(m, float4(positionOS, 1.0));
    float3x3 rot = (float3x3)m;
    normalOS = normalize(mul(rot, normalOS));
    tangentOS = normalize(mul(rot, tangentOS));
}

void TJBakeSkin(float4 boneIndices, float4 boneWeights, inout float3 positionOS, inout float3 normalOS, inout float3 tangentOS)
{
    TJBakePose(boneIndices, boneWeights, TJBAKE_CUR, TJBAKE_PREV, positionOS, normalOS, tangentOS);
}

#endif
