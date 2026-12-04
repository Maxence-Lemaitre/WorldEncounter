// Shader URP (Forward / Forward+) du mode VoxelWorld.
// Poids par sommet : COLOR = surface, sous-couche, roche, accent ; TEXCOORD0 = poids des biomes 0..3 ; TEXCOORD1 = biomes 4..7.
// Chaque biome désigne 4 tranches d une Texture2DArray (_BiomeMats) ; mélange triplanar, branches dynamiques sur les poids nuls.
Shader "EasyTerrain/Voxel/Lit"
{
    Properties
    {
        [NoScaleOffset] _Textures("Textures (array)", 2DArray) = "white" {}
        _TileSize("Taille de répétition (m)", Float) = 4
        _Smoothness("Smoothness", Range(0, 1)) = 0.05
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D_ARRAY(_Textures);
        SAMPLER(sampler_Textures);

        CBUFFER_START(UnityPerMaterial)
            float4 _BiomeMats[8];
            float _TileSize;
            half _Smoothness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 slots : COLOR;
                half4 biomesLow : TEXCOORD0;
                half4 biomesHigh : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 slots : TEXCOORD2;
                half4 biomesLow : TEXCOORD3;
                half4 biomesHigh : TEXCOORD4;
                half fogFactor : TEXCOORD5;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.slots = i.slots;
                o.biomesLow = i.biomesLow;
                o.biomesHigh = i.biomesHigh;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // Anti-répétition : deux échantillons à échelles/rotations différentes mélangés par un bruit large (jamais la même
            // grille deux fois), plus une variation de teinte à très grande échelle. Statiques = partagées par les appels.
            static float2 sUV[3], sUV2[3];
            static float4 sG[3], sG2[3];
            static half3 sBW;
            static half sMix;

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float VNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x), lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
            }

            float2 Rot2(float2 uv) { return float2(uv.x * 0.43 - uv.y * 0.32, uv.x * 0.32 + uv.y * 0.43) + 0.37; }
            float4 RotG(float4 g) { return float4(Rot2(g.xy) - 0.37, Rot2(g.zw) - 0.37); }

            half3 SampleAxis(int a, float slice)
            {
                half3 c1 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Textures, sampler_Textures, sUV[a], slice, sG[a].xy, sG[a].zw).rgb;
                half3 c2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_Textures, sampler_Textures, sUV2[a], slice, sG2[a].xy, sG2[a].zw).rgb;
                c2 = c2 / (dot(c2, 0.333h) + 1e-3h) * dot(c1, 0.333h);        // même luminance locale : le mélange ne crée pas de taches
                return lerp(c1, c2, sMix);
            }

            half3 SampleTri(float slice)
            {
                half3 c = 0;
                if (sBW.x > 0) c += sBW.x * SampleAxis(0, slice);
                if (sBW.y > 0) c += sBW.y * SampleAxis(1, slice);
                if (sBW.z > 0) c += sBW.z * SampleAxis(2, slice);
                return c;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 normalWS = normalize(i.normalWS);

                float inv = rcp(_TileSize);
                float2 uvX = i.positionWS.zy * inv, uvY = i.positionWS.xz * inv, uvZ = i.positionWS.xy * inv;
                sUV[0] = uvX; sUV[1] = uvY; sUV[2] = uvZ;
                sG[0] = float4(ddx(uvX), ddy(uvX)); sG[1] = float4(ddx(uvY), ddy(uvY)); sG[2] = float4(ddx(uvZ), ddy(uvZ));
                [unroll] for (int k = 0; k < 3; k++) { sUV2[k] = Rot2(sUV[k]) * 0.57; sG2[k] = RotG(sG[k]) * 0.57; }

                float3 wp = i.positionWS;
                sMix = smoothstep(0.25, 0.75, VNoise(wp.xz * 0.045 + wp.y * 0.03 + 3.1));
                half macro = 0.84h + 0.32h * VNoise(wp.xz * 0.012 + wp.y * 0.017 + 11.7);

                half3 bw = pow(abs(normalWS), 4);
                bw = (bw < 0.05h) ? 0 : bw;
                bw /= max(bw.x + bw.y + bw.z, 1e-4h);
                sBW = bw;

                half4 sw = i.slots;
                sw /= max(sw.x + sw.y + sw.z + sw.w, 1e-4h);

                half3 albedo = 0;
                half total = 0;
                [unroll] for (int b = 0; b < 8; b++)
                {
                    half w = b < 4 ? i.biomesLow[b & 3] : i.biomesHigh[b & 3];
                    if (w > 0.01h)
                    {
                        float4 ids = _BiomeMats[b];
                        half3 col = 0;
                        if (sw.x > 0.01h) col += sw.x * SampleTri(ids.x);
                        if (sw.y > 0.01h) col += sw.y * SampleTri(ids.y);
                        if (sw.z > 0.01h) col += sw.z * SampleTri(ids.z);
                        if (sw.w > 0.01h) col += sw.w * SampleTri(ids.w);
                        albedo += w * col;
                        total += w;
                    }
                }
                albedo = albedo / max(total, 1e-4h) * macro;

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.positionCS = i.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1.0), i.fogFactor);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.smoothness = _Smoothness;
                s.occlusion = 1;
                s.alpha = 1;

                half4 color = UniversalFragmentPBR(inputData, s);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1);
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings ShadowVert(Attributes i)
            {
                Varyings o;
                float3 positionWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 ShadowFrag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings DepthVert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }

            half DepthFrag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
}
