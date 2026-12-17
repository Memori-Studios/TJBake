// TJBake unit shader: URP Lit shading over GPU skinning from a bone matrix texture. Own vertex entry per pass, URP's pass bodies.
Shader "TJBake/Unit"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.2
        _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic", 2D) = "white" {}
        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _SpecGlossMap("Specular", 2D) = "white" {}
        [ToggleOff] _SpecularHighlights("Specular Highlights", Float) = 1.0
        [ToggleOff] _EnvironmentReflections("Environment Reflections", Float) = 1.0
        _BumpScale("Scale", Float) = 1.0
        _BumpMap("Normal Map", 2D) = "bump" {}
        _Parallax("Scale", Range(0.005, 0.08)) = 0.005
        _ParallaxMap("Height Map", 2D) = "black" {}
        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion", 2D) = "white" {}
        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}
        _DetailMask("Detail Mask", 2D) = "white" {}
        _DetailAlbedoMapScale("Scale", Range(0.0, 2.0)) = 1.0
        _DetailAlbedoMap("Detail Albedo x2", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Scale", Range(0.0, 2.0)) = 1.0
        [Normal] _DetailNormalMap("Normal Map", 2D) = "bump" {}
        [HideInInspector] _ClearCoatMask("_ClearCoatMask", Float) = 0.0
        [HideInInspector] _ClearCoatSmoothness("_ClearCoatSmoothness", Float) = 0.0
        _Surface("__surface", Float) = 0.0
        _Blend("__blend", Float) = 0.0
        _Cull("__cull", Float) = 2.0
        [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0
        _QueueOffset("Queue offset", Float) = 0.0

        [NoScaleOffset] _BoneTex("Bone Matrices", 2D) = "black" {}
        [HideInInspector] _GpuAnimCur("Animation state", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GpuAnimPrev("Previous clip state", Vector) = (0, 0, 0, 0)

        // Alpha 0 means this unit never shows blood.
        _BloodColor("Blood", Color) = (0, 0, 0, 0)
        [NoScaleOffset] _BloodMask("Blood Mask", 2D) = "black" {}
        _BloodTiling("Blood Tiling", Float) = 1.2
        _BloodGloss("Blood Gloss", Range(0.0, 1.0)) = 0.6
        [HideInInspector] _UnitBlood("Blood and stone state", Vector) = (0, 0, 0, 0)
        [HideInInspector] _UnitFlash("Hit flash", Float) = 0
        [HideInInspector] _UnitTint("Tint and its strength", Vector) = (0, 0, 0, 0)
        [HideInInspector] _UnitOutline("Outline colour and width", Vector) = (0, 0, 0, 0)
        [HideInInspector] _UnitFoil("Foil sheen", Float) = 0
        [HideInInspector] _UnitOutlineLayers("Outline states", Float) = 0
        // The stencil bit (4 or 8) a material whose Outline pass is on marks with its body and its outline steers round. 0
        // marks nothing and draws no outline. Two bits let a host keep a crowd's outlines from cutting a lone unit's.
        [HideInInspector] _UnitSilhouette("Silhouette stencil bit", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "AlwaysRenderMotionVectors" = "true" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite [_ZWrite]
            Cull [_Cull]
            AlphaToMask [_AlphaToMask]
            Stencil { Ref [_UnitSilhouette] WriteMask [_UnitSilhouette] Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TJBakeForwardVertex
            #pragma fragment TJBakeForwardFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _ _TJBAKE_VANISH
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "TJBakeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "TJBakeSkinning.hlsl"

            struct TJBakeAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 texcoord : TEXCOORD0;
                float2 staticLightmapUV : TEXCOORD1;
                float2 dynamicLightmapUV : TEXCOORD2;
                float4 boneIndices : TEXCOORD3;
                float4 boneWeights : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // URP's Varyings plus the bind-pose position and normal, so the blood mask sits still on the body in every pose.
            struct TJBakeVaryings
            {
                Varyings lit;
                float3 bindPosOS : TEXCOORD11;
                float3 bindNormalOS : TEXCOORD12;
            };

            TJBakeVaryings TJBakeForwardVertex(TJBakeAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Attributes a = (Attributes)0;
                a.positionOS = v.positionOS;
                a.normalOS = v.normalOS;
                a.tangentOS = v.tangentOS;
                a.texcoord = v.texcoord;
                a.staticLightmapUV = v.staticLightmapUV;
                a.dynamicLightmapUV = v.dynamicLightmapUV;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                TJBakeVaryings o;
                o.bindPosOS = v.positionOS.xyz;
                o.bindNormalOS = v.normalOS;
                float3 p = a.positionOS.xyz, n = a.normalOS, t = a.tangentOS.xyz;
                TJBakeSkin(v.boneIndices, v.boneWeights, p, n, t);
                a.positionOS.xyz = p;
                a.normalOS = n;
                a.tangentOS.xyz = t;
                o.lit = LitPassVertex(a);
                return o;
            }

            // URP's LitPassFragment with the vanish's cut first, and the blood stain, stone, foil, tint, flash and vanish edge
            // applied after the surface setup. No parallax: the shader has no height map.
            void TJBakeForwardFragment(TJBakeVaryings input, out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input.lit);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input.lit);

                half vanishEdge = TJBakeVanish(input.bindPosOS);
                SurfaceData surfaceData;
                InitializeStandardLitSurfaceData(input.lit.uv, surfaceData);
                TJBakeApplyBlood(input.bindPosOS, input.bindNormalOS, surfaceData);
                TJBakeApplyStone(surfaceData);

            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.lit.positionCS);
            #endif

                InputData inputData;
                InitializeInputData(input.lit, surfaceData.normalTS, inputData);
                SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.lit.uv, _BaseMap));

                // The foil goes under the tint and the tint under the flash, so a status and a hit still read over both.
                TJBakeApplyFoil(inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS, surfaceData);
                TJBakeApplyTint(surfaceData);
                TJBakeApplyFlash(surfaceData);
                TJBakeApplyVanishEdge(vanishEdge, surfaceData);

            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(input.lit.positionCS, surfaceData, inputData);
            #endif

                InitializeBakedGIData(input.lit, inputData);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                TJBakeApplyReadability(inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS, surfaceData.albedo, color.rgb);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = OutputAlpha(color.a, IsSurfaceTypeTransparent(_Surface));
                outColor = color;

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        // An inverted hull: the back faces again, pushed out along smoothed normals and drawn flat in the outline colour,
        // so a rim shows round the body. URP draws this tag in its opaque pass right after an object's UniversalForward, so
        // no renderer feature is needed. The stencil keeps it off every pixel a body marked with its _UnitSilhouette bit
        // covers, so it rims the silhouette only, never a gap between the body's parts. A unit whose outline width is 0 is
        // collapsed before skinning and costs only the vertex call.
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Cull Front
            ZWrite On
            ZTest LEqual
            Stencil { Ref [_UnitSilhouette] ReadMask [_UnitSilhouette] Comp NotEqual }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TJBakeOutlineVertex
            #pragma fragment TJBakeOutlineFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "TJBakeInput.hlsl"
            #include "TJBakeSkinning.hlsl"

            struct TJBakeOutlineAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 boneIndices : TEXCOORD3;
                float4 boneWeights : TEXCOORD4;
                // Normals averaged at each corner by the loader; a hard-edged mesh pushed out along its own would split.
                float3 smoothNormalOS : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct TJBakeOutlineVaryings
            {
                float4 positionCS : SV_POSITION;
                nointerpolation half3 color : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            TJBakeOutlineVaryings TJBakeOutlineVertex(TJBakeOutlineAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                TJBakeOutlineVaryings o;
                float4 outline = TJBAKE_OUTLINE;
                o.color = outline.rgb;
                o.fogFactor = 0;
                // A vanishing body (a negative tint strength) drops its outline, which would hold its shape round the holes.
                UNITY_BRANCH
                if (outline.w <= 0.0 || TJBAKE_TINT.a < 0.0)
                {
                    // Every vertex at one point outside the view: the triangles have no area and nothing is drawn.
                    o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }
                // A mesh without smoothed normals falls back to its own.
                float3 p = v.positionOS.xyz, n = any(v.smoothNormalOS) ? v.smoothNormalOS : v.normalOS, t = float3(1, 0, 0);
                TJBakeSkin(v.boneIndices, v.boneWeights, p, n, t);
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(p));
                float3 normalVS = normalize(TransformWorldToViewDir(TransformObjectToWorldNormal(n)));
                // Wider with distance, so the outline is the same share of the screen near and far.
                positionVS += normalVS * (-positionVS.z * outline.w / 1000.0);
                o.positionCS = TransformWViewToHClip(positionVS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 TJBakeOutlineFragment(TJBakeOutlineVaryings input) : SV_Target
            {
                return half4(MixFog(input.color, input.fogFactor), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex MotionVertex
            #pragma fragment MotionFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_local_fragment _ _TJBAKE_VANISH
            #pragma multi_compile_vertex _ _TJBAKE_MOTION_HISTORY
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "TJBakeInput.hlsl"
            #include "TJBakeSkinning.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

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
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TJBakeShadowVertex
            #pragma fragment TJBakeShadowFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local _ _TJBAKE_VANISH
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "TJBakeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #include "TJBakeSkinning.hlsl"

            struct TJBakeAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 texcoord : TEXCOORD0;
                float4 boneIndices : TEXCOORD3;
                float4 boneWeights : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // URP's Varyings, plus the bind-pose position where the shadow vanishes with its body.
            struct TJBakeShadowVaryings
            {
                Varyings shadow;
            #if defined(_TJBAKE_VANISH)
                float3 bindPosOS : TEXCOORD7;
            #endif
            };

            TJBakeShadowVaryings TJBakeShadowVertex(TJBakeAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                TJBakeShadowVaryings o = (TJBakeShadowVaryings)0;
                UNITY_BRANCH
                if (_UnitShadowOff > 0.5)
                {
                    // Every vertex at one point outside the view: no shadow, and no skinning paid for it.
                    o.shadow.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return o;
                }
                Attributes a = (Attributes)0;
                a.positionOS = v.positionOS;
                a.normalOS = v.normalOS;
                a.texcoord = v.texcoord;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
            #if defined(_TJBAKE_VANISH)
                o.bindPosOS = v.positionOS.xyz;
            #endif
                float3 p = a.positionOS.xyz, n = a.normalOS, t = float3(1, 0, 0);
                TJBakeSkin(v.boneIndices, v.boneWeights, p, n, t);
                a.positionOS.xyz = p;
                a.normalOS = n;
                o.shadow = ShadowPassVertex(a);
                return o;
            }

            half4 TJBakeShadowFragment(TJBakeShadowVaryings input) : SV_TARGET
            {
            #if defined(_TJBAKE_VANISH)
                UNITY_SETUP_INSTANCE_ID(input.shadow);
                TJBakeVanish(input.bindPosOS);
            #endif
                return ShadowPassFragment(input.shadow);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TJBakeDepthVertex
            #pragma fragment DepthOnlyFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "TJBakeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #include "TJBakeSkinning.hlsl"

            struct TJBakeAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 texcoord : TEXCOORD0;
                float4 boneIndices : TEXCOORD3;
                float4 boneWeights : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings TJBakeDepthVertex(TJBakeAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Attributes a = (Attributes)0;
                a.position = v.positionOS;
                a.texcoord = v.texcoord;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                float3 p = a.position.xyz, n = v.normalOS, t = float3(1, 0, 0);
                TJBakeSkin(v.boneIndices, v.boneWeights, p, n, t);
                a.position.xyz = p;
                return DepthOnlyVertex(a);
            }
            ENDHLSL
        }

        // Depth of the instances in one outline state, for a host's screen-space outline. The host sets
        // _UnitOutlineDrawLayer to one state's bit before each draw, so a state change is a per-instance value, never a
        // new render filter. An instance without that bit is collapsed before skinning and costs only the vertex call.
        Pass
        {
            Name "OutlineDepth"
            Tags { "LightMode" = "TJBakeOutlineDepth" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TJBakeOutlineDepthVertex
            #pragma fragment DepthOnlyFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "TJBakeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #include "TJBakeSkinning.hlsl"

            struct TJBakeAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 texcoord : TEXCOORD0;
                float4 boneIndices : TEXCOORD3;
                float4 boneWeights : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings TJBakeOutlineDepthVertex(TJBakeAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_BRANCH
                if (((uint)TJBAKE_OUTLINE_LAYERS & (uint)_UnitOutlineDrawLayer) == 0u)
                {
                    // Every vertex at one point outside the view: the triangles have no area and nothing is drawn.
                    Varyings none = (Varyings)0;
                    none.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return none;
                }
                Attributes a = (Attributes)0;
                a.position = v.positionOS;
                a.texcoord = v.texcoord;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                float3 p = a.position.xyz, n = v.normalOS, t = float3(1, 0, 0);
                TJBakeSkin(v.boneIndices, v.boneWeights, p, n, t);
                a.position.xyz = p;
                return DepthOnlyVertex(a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex TJBakeDepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma shader_feature_local_vertex _TJBAKE_PACKED_BONES

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "TJBakeInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            #include "TJBakeSkinning.hlsl"

            struct TJBakeAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            #if defined(_NORMALMAP)
                float4 tangentOS : TANGENT;
            #endif
                float2 texcoord : TEXCOORD0;
                float4 boneIndices : TEXCOORD3;
                float4 boneWeights : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings TJBakeDepthNormalsVertex(TJBakeAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Attributes a = (Attributes)0;
                a.positionOS = v.positionOS;
                // The pass writes depth and a normal: only a normal map needs the mesh's tangent.
            #if defined(_NORMALMAP)
                a.tangentOS = v.tangentOS;
            #else
                a.tangentOS = float4(1, 0, 0, 1);
            #endif
                a.texcoord = v.texcoord;
                a.normal = v.normalOS;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                float3 p = a.positionOS.xyz, n = a.normal, t = a.tangentOS.xyz;
                TJBakeSkin(v.boneIndices, v.boneWeights, p, n, t);
                a.positionOS.xyz = p;
                a.normal = n;
                a.tangentOS.xyz = t;
                return DepthNormalsVertex(a);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
