// DarkWater / Ocean : eau URP "dark fantasy".
// Prérequis : URP avec "Depth Texture" et "Opaque Texture" activés (menu Tools > DarkWater > Activer Depth + Opaque Texture).
//
//  vertex : 4 vagues de Gerstner (hauteur + déplacement horizontal), pilotées par WaterSurface
//  pixel  : normales détaillées -> profondeur (depth buffer) -> réfraction + absorption -> caustiques
//           -> reflets (cubemap de la scène) + soleil -> diffusion aux crêtes -> écume (rivage + crêtes) -> lueur spectrale
Shader "DarkWater/Ocean"
{
    Properties
    {
        [Header(Water color)]
        _ShallowColor ("Shallow Color", Color) = (0.10, 0.19, 0.18, 1)
        _DeepColor ("Deep Color", Color) = (0.004, 0.018, 0.028, 1)
        _ScatterColor ("Scatter Color (crests)", Color) = (0.06, 0.22, 0.20, 1)
        _CrestColor ("Crest Color", Color) = (0.16, 0.30, 0.28, 1)
        _AbsorptionDepth ("Color Depth (m)", Range(0.2, 60)) = 10
        _Clarity ("Clarity (m)", Range(0.2, 40)) = 5
        _AbsorptionRGB ("Absorption RGB", Vector) = (1.0, 0.35, 0.25, 0)
        _CrestColorRange ("Crest Height Range (m)", Range(0.1, 10)) = 1.4
        _CrestColorAmount ("Crest Color Amount", Range(0, 1)) = 0.45

        [Header(Waves)]
        _WaveA ("Wave A (dirX, dirZ, steepness, wavelength)", Vector) = (0.34, 0.94, 0.10, 60)
        _WaveB ("Wave B", Vector) = (0.91, 0.42, 0.08, 31)
        _WaveC ("Wave C", Vector) = (-0.50, 0.87, 0.06, 17)
        _WaveD ("Wave D", Vector) = (0.94, -0.34, 0.04, 9)
        _Amplitude ("Amplitude", Range(0, 4)) = 1
        _WaveSpeed ("Wave Speed", Range(0, 4)) = 1

        [Header(Surface)]
        _Smoothness ("Smoothness", Range(0, 1)) = 0.9
        _ReflectionStrength ("Reflection Strength", Range(0, 2)) = 1
        _RefractionStrength ("Refraction Strength", Range(0, 0.2)) = 0.035
        _DetailStrength ("Detail Normal Strength", Range(0, 2)) = 0.55
        _DetailTiling ("Detail Tiling (1/m)", Range(0.005, 1)) = 0.09
        _DetailSpeed ("Detail Speed", Range(0, 3)) = 0.6
        _DetailFadeDistance ("Detail Fade Distance (m)", Range(20, 600)) = 160
        _EdgeSoftness ("Edge Softness (m)", Range(0.01, 3)) = 0.25

        [Header(Foam)]
        _FoamColor ("Foam Color", Color) = (0.78, 0.82, 0.84, 1)
        _ShoreFoamWidth ("Shore Foam Width (m)", Range(0.05, 6)) = 1.6
        _CrestFoamThreshold ("Crest Foam Threshold", Range(0, 0.5)) = 0.10
        _FoamIntensity ("Foam Intensity", Range(0, 2)) = 1

        [Header(Shore waves and ripples)]
        _ShoreWaveRange ("Shore Wave Range (m of depth)", Range(0.5, 30)) = 8
        _ShoreWaveSpacing ("Shore Wave Spacing (m of depth)", Range(0.3, 10)) = 2.5
        _ShoreWaveSpeed ("Shore Wave Speed", Range(0, 2)) = 0.35
        _ShoreWaveIntensity ("Shore Wave Intensity", Range(0, 2)) = 1
        _RippleStrength ("Ripple Normal Strength", Range(0, 6)) = 2
        _RippleFoam ("Ripple Foam", Range(0, 2)) = 0.8

        [Header(Caustics and spectral glow)]
        _CausticsIntensity ("Caustics Intensity", Range(0, 4)) = 1.2
        _CausticsTiling ("Caustics Tiling (1/m)", Range(0.02, 1)) = 0.18
        _GlowColor ("Glow Color", Color) = (0.2, 0.9, 0.7, 1)
        _GlowIntensity ("Glow Intensity", Range(0, 4)) = 0

        [Header(Flow (eau douce, couleurs de sommets du maillage))]
        [Toggle(_FLOW_ON)] _UseFlow ("Courant (rivières) : pas de houle, normales et écume qui suivent le courant", Float) = 0
        _FlowSpeed ("Flow Speed (m/s)", Range(0, 10)) = 3
        _FlowFoam ("Flow Foam", Range(0, 1)) = 0.5

        [Header(Textures)]
        [NoScaleOffset] _NormalA ("Normal A", 2D) = "bump" {}
        [NoScaleOffset] _NormalB ("Normal B", 2D) = "bump" {}
        [NoScaleOffset] _FoamTex ("Foam", 2D) = "white" {}
        [NoScaleOffset] _CausticsTex ("Caustics", 2D) = "black" {}
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            // Variante "eau douce" : sans vagues de Gerstner, ni ombres, ni caustiques, ni lueur, avec courant (plus légère que l'océan).
            #pragma shader_feature_local _FLOW_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalA);    SAMPLER(sampler_NormalA);
            TEXTURE2D(_NormalB);    SAMPLER(sampler_NormalB);
            TEXTURE2D(_FoamTex);    SAMPLER(sampler_FoamTex);
            TEXTURE2D(_CausticsTex); SAMPLER(sampler_CausticsTex);

            // Horloge globale écrite par WaterSurface (permet à la physique C# d'être synchronisée avec le shader).
            float _DarkWaterTime;

            // Ondulations interactives (WaterRipples) : R = hauteur. Area = (centreX, centreZ, taille m, 1/résolution). Taille 0 = désactivé.
            TEXTURE2D(_DarkWaterRipples); SAMPLER(sampler_DarkWaterRipples);
            float4 _DarkWaterRippleArea;

            // Zones d'eau locales (WaterZoneManager), 8 max, triées par priorité.
            #define DW_MAX_ZONES 8
            float _DarkWaterZoneCount;
            float4 _DarkWaterZoneShape[DW_MAX_ZONES];   // cx, cz, demi-taille x, demi-taille z
            float4 _DarkWaterZoneParam[DW_MAX_ZONES];   // cos, sin, fondu (0..1), 0 = boîte / 1 = ellipse
            float4 _DarkWaterZoneShallow[DW_MAX_ZONES]; // couleur peu profonde
            float4 _DarkWaterZoneDeep[DW_MAX_ZONES];    // couleur profonde
            float4 _DarkWaterZoneMisc[DW_MAX_ZONES];    // clarté x, écume x, vagues x, intensité
            float4 _DarkWaterZoneGlow[DW_MAX_ZONES];    // lueur additive (rgb déjà multiplié par l'intensité)

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _ScatterColor, _CrestColor, _FoamColor, _GlowColor;
                float4 _AbsorptionRGB;
                float4 _WaveA, _WaveB, _WaveC, _WaveD;
                float _AbsorptionDepth, _Clarity, _CrestColorRange, _CrestColorAmount;
                float _Amplitude, _WaveSpeed;
                float _Smoothness, _ReflectionStrength, _RefractionStrength;
                float _DetailStrength, _DetailTiling, _DetailSpeed, _DetailFadeDistance, _EdgeSoftness;
                float _ShoreFoamWidth, _CrestFoamThreshold, _FoamIntensity;
                float _CausticsIntensity, _CausticsTiling, _GlowIntensity;
                float _ShoreWaveRange, _ShoreWaveSpacing, _ShoreWaveSpeed, _ShoreWaveIntensity, _RippleStrength, _RippleFoam;
                float _FlowSpeed, _FlowFoam;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;       // eau douce : r,g = direction du courant (0.5 = nul), b = vitesse
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;   // normale de Gerstner (non normalisée en sortie du vertex)
                float4 waveData   : TEXCOORD2;   // x = hauteur de la vague, y = compression (écume de crête), z = brouillard
                float2 baseXZ     : TEXCOORD3;   // position horizontale avant déplacement (stable pour les textures)
                half3 flow        : TEXCOORD4;   // xy = direction du courant, z = vitesse 0..1
            };

            // Influence (0..1) de la zone i à la position monde xz : boîte ou ellipse orientée, bord adouci.
            float ZoneInfluence(int i, float2 xz)
            {
                float4 s = _DarkWaterZoneShape[i];
                float4 p = _DarkWaterZoneParam[i];
                float2 d = xz - s.xy;
                float2 l = float2(d.x * p.x - d.y * p.y, d.x * p.y + d.y * p.x) / max(s.zw, 1e-3);
                float dist = p.w > 0.5 ? length(l) : max(abs(l.x), abs(l.y));
                float w = saturate((1.0 - dist) / max(p.z, 1e-3));
                return w * w * (3.0 - 2.0 * w) * _DarkWaterZoneMisc[i].w;
            }

            // Une vague de Gerstner. wave = (dirX, dirZ, steepness, wavelength). amp = amplitude (zones comprises).
            void GerstnerWave(float4 wave, float2 xz, float t, float amp, inout float3 offset, inout float3 nrm, inout float compress)
            {
                float steep = wave.z;
                float k = 6.2831853 / max(wave.w, 0.01);
                float c = sqrt(9.81 / k);
                float2 d = normalize(wave.xy + 1e-5);
                float f = k * (dot(d, xz) - c * t);
                float a = steep / k * amp;
                float sinF, cosF;
                sincos(f, sinF, cosF);

                offset.x += d.x * a * cosF;
                offset.z += d.y * a * cosF;
                offset.y += a * sinF;

                float wa = k * a;
                nrm.x -= d.x * wa * cosF;
                nrm.z -= d.y * wa * cosF;
                nrm.y -= steep * wa * sinF;
                compress += steep * wa * sinF;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float2 baseXZ = posWS.xz;
                float t = _DarkWaterTime * _WaveSpeed;

                float3 offset = float3(0, 0, 0);
                float3 nrm = float3(0, 1, 0);
                float compress = 0;

                // Les zones (marais...) peuvent calmer ou agiter les vagues localement.
                float waveScale = 1.0;
                int zoneCount = (int)_DarkWaterZoneCount;
                for (int z = 0; z < DW_MAX_ZONES; z++)
                {
                    if (z >= zoneCount) break;
                    waveScale = lerp(waveScale, _DarkWaterZoneMisc[z].z, ZoneInfluence(z, baseXZ));
                }
                float amp = _Amplitude * waveScale;

                #if !defined(_FLOW_ON)
                GerstnerWave(_WaveA, baseXZ, t, amp, offset, nrm, compress);
                GerstnerWave(_WaveB, baseXZ, t, amp, offset, nrm, compress);
                GerstnerWave(_WaveC, baseXZ, t, amp, offset, nrm, compress);
                GerstnerWave(_WaveD, baseXZ, t, amp, offset, nrm, compress);
                #endif
                OUT.flow = half3(IN.color.rg * 2.0 - 1.0, IN.color.b);

                posWS += offset;
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = nrm;
                OUT.waveData = float4(offset.y, compress, ComputeFogFactor(OUT.positionCS.z), 0);
                OUT.baseXZ = baseXZ;
                return OUT;
            }

            half4 Frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 posWS = IN.positionWS;
                float3 viewVec = GetWorldSpaceViewDir(posWS);
                float dist = max(length(viewVec), 1e-4);
                float3 V = viewVec / dist;
                float fogFactor = IN.waveData.z;

                #if defined(_FLOW_ON)
                    Light mainLight = GetMainLight();   // eau douce : pas d'ombres reçues
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                    Light mainLight = GetMainLight(shadowCoord);
                #endif
                float3 L = mainLight.direction;
                float3 sunColor = mainLight.color * mainLight.shadowAttenuation;
                float3 ambient = SampleSH(float3(0, 1, 0));

                // --- Vu de dessous : surface simple et sombre (on est sous l'eau) ---
                float faceSign = IS_FRONT_VFACE(facing, 1.0, -1.0);
                if (faceSign < 0)
                {
                    float3 underCol = lerp(_ShallowColor.rgb, _DeepColor.rgb, 0.65) * (ambient + sunColor * 0.25) * 1.5;
                    return half4(MixFog(underCol, fogFactor), 0.92);
                }

                // --- Normale : Gerstner + deux normal maps qui défilent en sens opposés ---
                float tt = _DarkWaterTime * _DetailSpeed;
                float3 baseN = normalize(IN.normalWS);
                float detailFade = saturate(1.0 - dist / _DetailFadeDistance);
                #if defined(_FLOW_ON)
                    // Courant : deux phases décalées (flow map) qui se fondent l'une dans l'autre, pour que les ondulations
                    // glissent avec le courant sans jamais "sauter" quand la phase repart. speed = 0 : eau calme qui dérive.
                    float2 fdir = IN.flow.xy;
                    float flen = length(fdir);
                    float speed = flen > 0.05 ? saturate(IN.flow.z) : 0.0;
                    fdir = flen > 0.05 ? fdir / flen : float2(0, 0);
                    float2 fvel = fdir * speed * _FlowSpeed;                 // m/s
                    const float cycle = 1.6;
                    float ph0 = frac(_DarkWaterTime / cycle), ph1 = frac(_DarkWaterTime / cycle + 0.5);
                    float wph = abs(1.0 - 2.0 * ph0);                        // poids de la phase 0
                    float2 drift = float2(0.031, 0.017) * tt;
                    float2 p0 = (IN.baseXZ - fvel * (ph0 * cycle)) * _DetailTiling + drift;
                    float2 p1 = (IN.baseXZ - fvel * (ph1 * cycle)) * _DetailTiling + drift;
                    float3 nA = lerp(UnpackNormal(SAMPLE_TEXTURE2D(_NormalA, sampler_NormalA, p1)),
                                     UnpackNormal(SAMPLE_TEXTURE2D(_NormalA, sampler_NormalA, p0)), wph);
                    float3 nB = lerp(UnpackNormal(SAMPLE_TEXTURE2D(_NormalB, sampler_NormalB, p1 * 2.3 + 0.37)),
                                     UnpackNormal(SAMPLE_TEXTURE2D(_NormalB, sampler_NormalB, p0 * 2.3 + 0.37)), wph);
                    float2 detail = (nA.xy + nB.xy * 0.6) * (_DetailStrength * (0.6 + detailFade * 0.4) * (1.0 + speed * 0.9));
                #else
                    float2 uvA = IN.baseXZ * _DetailTiling + float2(0.031, 0.017) * tt;
                    float2 uvB = IN.baseXZ * (_DetailTiling * 2.3) + float2(-0.023, 0.041) * tt;
                    float3 nA = UnpackNormal(SAMPLE_TEXTURE2D(_NormalA, sampler_NormalA, uvA));
                    float3 nB = UnpackNormal(SAMPLE_TEXTURE2D(_NormalB, sampler_NormalB, uvB));
                    float2 detail = (nA.xy + nB.xy * 0.6) * (_DetailStrength * detailFade);
                #endif

                // --- Ondulations interactives (sillages, impacts) ---
                float rippleH = 0.0;
                float2 rippleGrad = float2(0, 0);
                if (_DarkWaterRippleArea.z > 0.0)
                {
                    float2 ruv = (IN.baseXZ - _DarkWaterRippleArea.xy) / _DarkWaterRippleArea.z + 0.5;
                    float2 edgeD = abs(ruv - 0.5);
                    float edge = 1.0 - smoothstep(0.38, 0.5, max(edgeD.x, edgeD.y));
                    float tx = _DarkWaterRippleArea.w;
                    rippleH = SAMPLE_TEXTURE2D(_DarkWaterRipples, sampler_DarkWaterRipples, ruv).r * edge;
                    float hL = SAMPLE_TEXTURE2D(_DarkWaterRipples, sampler_DarkWaterRipples, ruv - float2(tx, 0)).r;
                    float hR = SAMPLE_TEXTURE2D(_DarkWaterRipples, sampler_DarkWaterRipples, ruv + float2(tx, 0)).r;
                    float hD = SAMPLE_TEXTURE2D(_DarkWaterRipples, sampler_DarkWaterRipples, ruv - float2(0, tx)).r;
                    float hU = SAMPLE_TEXTURE2D(_DarkWaterRipples, sampler_DarkWaterRipples, ruv + float2(0, tx)).r;
                    rippleGrad = float2(hL - hR, hD - hU) * edge;
                }
                float3 N = normalize(baseN + float3(detail.x, 0, detail.y) + float3(rippleGrad.x, 0, rippleGrad.y) * _RippleStrength);

                // --- Zones d'eau locales : couleur, vase, lueur, écume (la dernière zone de la liste prime) ---
                float3 shallowC = _ShallowColor.rgb;
                float3 deepC = _DeepColor.rgb;
                float clarity = _Clarity;
                float foamMul = 1.0;
                float3 zoneGlow = float3(0, 0, 0);
                int zoneCount = (int)_DarkWaterZoneCount;
                for (int zi = 0; zi < DW_MAX_ZONES; zi++)
                {
                    if (zi >= zoneCount) break;
                    float zw = ZoneInfluence(zi, IN.baseXZ);
                    shallowC = lerp(shallowC, _DarkWaterZoneShallow[zi].rgb, zw);
                    deepC = lerp(deepC, _DarkWaterZoneDeep[zi].rgb, zw);
                    clarity *= lerp(1.0, _DarkWaterZoneMisc[zi].x, zw);
                    foamMul *= lerp(1.0, _DarkWaterZoneMisc[zi].y, zw);
                    zoneGlow += _DarkWaterZoneGlow[zi].rgb * zw;
                }
                clarity = max(clarity, 0.05);

                // --- Profondeur : distance entre la surface et ce qu'il y a derrière ---
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float surfEye = -TransformWorldToView(posWS).z;
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                float eyeDiff = max(sceneEye - surfEye, 0.0);

                // --- Réfraction : décale l'image du fond, sauf si un objet passe devant l'eau ---
                float2 refrUV = screenUV + N.xz * _RefractionStrength * saturate(eyeDiff * 0.5) / (1.0 + surfEye * 0.02);
                #if defined(_FLOW_ON)
                    // Eau douce : une seule lecture de profondeur (peu profonde, la parallaxe de réfraction est négligeable).
                    float rawDepthR = rawDepth;
                    float sceneEyeR = sceneEye;
                    refrUV = lerp(screenUV, refrUV, saturate(eyeDiff * 2.0));
                #else
                    float rawDepthR = SampleSceneDepth(refrUV);
                    float sceneEyeR = LinearEyeDepth(rawDepthR, _ZBufferParams);
                    if (sceneEyeR < surfEye)
                    {
                        refrUV = screenUV;
                        rawDepthR = rawDepth;
                        sceneEyeR = sceneEye;
                    }
                #endif

                #if UNITY_REVERSED_Z
                    float deviceDepth = rawDepthR;
                #else
                    float deviceDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1, rawDepthR);
                #endif
                #if defined(_FLOW_ON)
                    float3 seabedWS = ComputeWorldSpacePosition(screenUV, deviceDepth, UNITY_MATRIX_I_VP);
                #else
                    float3 seabedWS = ComputeWorldSpacePosition(refrUV, deviceDepth, UNITY_MATRIX_I_VP);
                #endif
                bool noSeabed = sceneEyeR > _ProjectionParams.z * 0.98;
                float waterDepth = noSeabed ? 1000.0 : max(posWS.y - seabedWS.y, 0.0);

                // --- Couleur du corps d'eau (change avec la profondeur et la hauteur de la vague) ---
                float depth01 = 1.0 - exp(-waterDepth / _AbsorptionDepth);
                float3 body = lerp(shallowC, deepC, depth01);
                float crestH = IN.waveData.x / _CrestColorRange;
                body = lerp(body, _CrestColor.rgb, saturate(crestH) * _CrestColorAmount);
                body *= lerp(0.65, 1.0, saturate(crestH * 0.5 + 0.5));

                // --- Fond vu à travers l'eau + caustiques ---
                float3 sceneCol = SampleSceneColor(refrUV);
                #if !defined(_FLOW_ON)   // caustiques : seulement sur l'océan (4 lectures de texture économisées sur l'eau douce)
                if (!noSeabed)
                {
                    float2 cuv = seabedWS.xz * _CausticsTiling;
                    float c1 = SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, cuv + float2(0.021, 0.013) * tt).r;
                    float c2 = SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, cuv * 0.73 - float2(0.017, -0.024) * tt).r;
                    float caustics = min(c1, c2) * 2.5;
                    float causticFade = exp(-waterDepth / (clarity * 0.8)) * saturate(waterDepth * 2.0);
                    sceneCol *= 1.0 + caustics * _CausticsIntensity * sunColor * causticFade;
                }
                #endif

                float3 absorb = exp(-waterDepth * _AbsorptionRGB.rgb / clarity);
                float3 lightOnBody = ambient + sunColor * saturate(L.y) * 0.6;
                float3 underwater = sceneCol * absorb + body * lightOnBody * (1.0 - absorb);

                // --- Reflets : cubemap de la scène (ciel ou reflection probe) ---
                float NdotV = saturate(dot(N, V));
                float fresnel = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);
                float3 R = reflect(-V, N);
                R.y = abs(R.y);
                float rough = 1.0 - _Smoothness;
                float mip = rough * (1.7 - 0.7 * rough) * 6.0;
                half4 envEncoded = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, R, mip);
                float3 reflection = DecodeHDREnvironment(envEncoded, unity_SpecCube0_HDR) * _ReflectionStrength;
                float3 col = lerp(underwater, reflection, saturate(fresnel));

                // --- Reflet du soleil ---
                float3 H = normalize(L + V);
                float specPower = exp2(_Smoothness * 11.0 + 1.0);
                float spec = min(pow(saturate(dot(N, H)), specPower) * (specPower + 8.0) * 0.0398, 8.0);
                float specFresnel = 0.02 + 0.98 * pow(1.0 - saturate(dot(V, H)), 5.0);
                col += spec * specFresnel * sunColor * saturate(dot(N, L));

                // --- Lumière qui traverse les crêtes ---
                float sss = pow(saturate(dot(V, -L + N * 0.2)), 3.0) * saturate(crestH + 0.3);
                col += _ScatterColor.rgb * sss * sunColor * 1.5;

                // --- Écume : rivage (depth buffer) + crêtes (compression de Gerstner) ---
                float foamA = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, IN.baseXZ * 0.17 + float2(0.013, 0.021) * tt).r;
                float shore = 1.0 - saturate(eyeDiff / _ShoreFoamWidth);
                #if defined(_FLOW_ON)
                    float foamNoise = saturate(foamA * 1.5);
                    // Berge de rivière : liseré doux et continu (le seuil dur de l'océan découpait des dents le long de la rive).
                    float shoreFoam = shore * shore * shore * (0.5 + 0.5 * foamNoise) * 0.6;
                    // Écume d'eau vive : traînées étirées dans le sens du courant, d'autant plus marquées que l'eau est rapide.
                    float2 perp = float2(-fdir.y, fdir.x);
                    float2 fuv = float2(dot(IN.baseXZ, perp) * 0.45, (dot(IN.baseXZ, fdir) - _DarkWaterTime * speed * _FlowSpeed) * 0.16);
                    float streak = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, fuv).r;
                    float crestFoam = saturate((streak - 0.55) * 4.0) * smoothstep(0.35, 1.0, speed) * _FlowFoam;
                #else
                    float foamB = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, IN.baseXZ * 0.41 - float2(0.019, 0.011) * tt).r;
                    float foamNoise = saturate(foamA * foamB * 2.0);
                    float pulse = 0.65 + 0.35 * sin(_DarkWaterTime * 1.3 + eyeDiff * 2.0);
                    float shoreFoam = saturate((shore * pulse - (1.0 - foamNoise) * 0.75) * 4.0);
                    float crestFoam = saturate((IN.waveData.y - _CrestFoamThreshold) * 6.0) * foamNoise;
                #endif

                // Vagues de rivage : bandes d'écume qui avancent vers la côte (et autour des rochers), pilotées par la profondeur.
                float swashMask = saturate(1.0 - waterDepth / _ShoreWaveRange) * saturate(waterDepth * 3.0);
                float swashPhase = frac(waterDepth / _ShoreWaveSpacing + _DarkWaterTime * _ShoreWaveSpeed);
                float swashBand = smoothstep(0.0, 0.08, swashPhase) * (1.0 - smoothstep(0.08, 0.55, swashPhase));
                float swash = swashBand * swashMask * smoothstep(0.2, 0.75, foamA * 1.7) * _ShoreWaveIntensity;

                // Écume des ondulations (sillages, impacts)
                float rippleFoam = saturate((abs(rippleH) - 0.12) * 5.0) * foamNoise * _RippleFoam;

                float foam = saturate(shoreFoam + crestFoam + swash + rippleFoam) * _FoamIntensity * foamMul;
                float3 foamCol = _FoamColor.rgb * (ambient * 0.8 + sunColor * 0.5);
                col = lerp(col, foamCol, saturate(foam));

                // --- Lueur spectrale (dark fantasy) : veines lumineuses dans les eaux profondes ---
                #if !defined(_FLOW_ON)
                float glowPattern = SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, IN.baseXZ * 0.05 + float2(0.006, 0.004) * tt).r;
                float glowPulse = 0.6 + 0.4 * sin(_DarkWaterTime * 0.7 + IN.baseXZ.x * 0.05);
                col += (_GlowColor.rgb * _GlowIntensity + zoneGlow) * glowPattern * glowPulse * depth01 * (1.0 - saturate(foam));
                #endif

                col = MixFog(col, fogFactor);
                float alpha = saturate(max(saturate(eyeDiff / _EdgeSoftness), foam));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
