// Eau URP sans texture : profondeur (couleur + transparence), vagues procédurales, réfraction, reflets du ciel,
// reflet spéculaire du soleil et écume de rivage. Nécessite "Depth Texture" et "Opaque Texture" activés dans l'asset URP.
Shader "EasyTerrain/ProceduralWater"
{
    Properties
    {
        _ShallowColor ("Eau peu profonde", Color) = (0.20, 0.62, 0.62, 1)
        _DeepColor ("Eau profonde", Color) = (0.01, 0.10, 0.20, 1)
        _DepthDistance ("Profondeur de transition (m)", Float) = 14
        _ClarityDepth ("Profondeur où le fond disparaît (m)", Float) = 9
        _FoamColor ("Écume", Color) = (1, 1, 1, 1)
        _FoamWidth ("Largeur de l'écume (m)", Float) = 1.6
        _WaveScale ("Taille des vagues (m)", Float) = 26
        _WaveSpeed ("Vitesse des vagues", Float) = 0.6
        _NormalStrength ("Force des vagues", Range(0, 2)) = 0.3
        _RefractionStrength ("Réfraction", Range(0, 0.1)) = 0.03
        _Smoothness ("Netteté des reflets", Range(0.3, 1)) = 0.92
        _FlowSpeed ("Vitesse du courant (m/s)", Float) = 3
        _FlowFoam ("Écume des eaux vives", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float _DepthDistance, _ClarityDepth, _FoamWidth, _WaveScale, _WaveSpeed;
                float _NormalStrength, _RefractionStrength, _Smoothness, _FlowSpeed, _FlowFoam;
            CBUFFER_END

            // Couleur de sommet : r,g = direction du courant (0.5 = nul), b = vitesse. Les lacs et la mer n'en ont pas.
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 flow : TEXCOORD1;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.flow = half3(v.color.rg * 2.0 - 1.0, v.color.b);
                return o;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x),
                            lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
            }

            // Hauteur de vague : trois couches de bruit qui défilent dans des directions différentes.
            float WaveHeight(float2 p, float t)
            {
                float h = ValueNoise(p * 1.00 + float2(t * 0.9, t * 0.4));
                h += 0.5  * ValueNoise(p * 2.13 + float2(-t * 0.7, t * 0.8) + 17.3);
                h += 0.25 * ValueNoise(p * 4.70 + float2(t * 0.5, -t * 1.1) + 41.9);
                return h;
            }

            float3 WaveNormal(float2 posXZ, float t)
            {
                float2 p = posXZ / max(_WaveScale, 0.1);
                const float e = 0.05;
                float h0 = WaveHeight(p, t);
                float hx = WaveHeight(p + float2(e, 0), t);
                float hz = WaveHeight(p + float2(0, e), t);
                float2 g = float2(hx - h0, hz - h0) / e;
                return normalize(float3(-g.x * _NormalStrength, 1.0, -g.y * _NormalStrength));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float3 viewDir = normalize(GetCameraPositionWS() - i.positionWS);
                // Courant : deux couches de vagues qui glissent le long de l'écoulement et se fondent l'une dans l'autre,
                // pour que le motif avance sans s'étirer à l'infini.
                float2 flowDir = i.flow.xy;
                float flowLen = length(flowDir);
                float speed = flowLen > 0.05 ? saturate(i.flow.z) : 0.0;
                flowDir = flowLen > 0.05 ? flowDir / flowLen : float2(0, 0);
                float2 flowVel = flowDir * speed * _FlowSpeed;
                const float cycle = 1.4;
                float ph0 = frac(_Time.y / cycle), ph1 = frac(_Time.y / cycle + 0.5);
                float blend = abs(2.0 * ph0 - 1.0);
                float3 n0 = WaveNormal(i.positionWS.xz - flowVel * ph0 * cycle, t);
                float3 n1 = WaveNormal(i.positionWS.xz - flowVel * ph1 * cycle, t);
                float3 n = normalize(lerp(n1, n0, blend));
                n.xz *= 1.0 + speed * 0.8;
                n = normalize(n);

                float2 screenUV = i.positionCS.xy / _ScaledScreenParams.xy;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfaceEye = i.positionCS.w;
                float depthDiff = max(0.0, sceneEye - surfaceEye);

                // Réfraction : le fond est décalé par les vagues, mais pas si l'objet vu est devant l'eau.
                float2 refrUV = screenUV + n.xz * _RefractionStrength;
                float refrScene = LinearEyeDepth(SampleSceneDepth(refrUV), _ZBufferParams);
                refrUV = refrScene < surfaceEye ? screenUV : refrUV;
                half3 seabed = SampleSceneColor(refrUV);

                float depthT = 1.0 - exp(-depthDiff / max(_DepthDistance, 0.01));
                half3 waterTint = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthT);
                float seeThrough = exp(-depthDiff / max(_ClarityDepth, 0.01));
                half3 color = lerp(waterTint, seabed * _ShallowColor.rgb * 1.4, seeThrough * 0.85);

                // Reflet du ciel (Fresnel) et reflet du soleil.
                float fresnel = pow(1.0 - saturate(dot(n, viewDir)), 4.0);
                // Reflet du ciel : couleur ambiante (SH) dans la direction réfléchie, stable même sans Reflection Probe.
                float3 reflDir = reflect(-viewDir, n);
                half3 refl = SampleSH(reflDir) * 1.15 + half3(0.05, 0.08, 0.12);
                color = lerp(color, refl, saturate(0.04 + fresnel * 0.95));

                Light mainLight = GetMainLight();
                float3 halfDir = normalize(mainLight.direction + viewDir);
                float spec = pow(saturate(dot(n, halfDir)), lerp(60.0, 700.0, _Smoothness));
                color += mainLight.color * spec * 0.55 * mainLight.distanceAttenuation;
                color += mainLight.color * saturate(dot(n, mainLight.direction)) * 0.05 * waterTint;

                // Écume de rivage : bande étroite là où le fond affleure, grignotée par un bruit mobile.
                float foamNoise = ValueNoise(i.positionWS.xz * 0.9 + float2(t * 0.6, -t * 0.4)) * 0.6
                                + ValueNoise(i.positionWS.xz * 2.7 - float2(t * 0.3, t * 0.5)) * 0.4;
                float shoreLine = 1.0 - saturate(depthDiff / max(_FoamWidth, 0.01) * (0.55 + 0.9 * foamNoise));
                color = lerp(color, _FoamColor.rgb * (0.7 + 0.3 * mainLight.color), saturate(shoreLine * shoreLine * 1.4));

                // Eaux vives : traînées d'écume allongées dans le sens du courant, surtout là où ça descend vite.
                if (speed > 0.35)
                {
                    float2 perp = float2(-flowDir.y, flowDir.x);
                    float along = dot(i.positionWS.xz, flowDir) * 0.18 - _Time.y * speed * _FlowSpeed * 0.18;
                    float across = dot(i.positionWS.xz, perp) * 1.1;
                    float streak = ValueNoise(float2(along, across)) * 0.65 + ValueNoise(float2(along * 2.3 + 7.0, across * 2.1)) * 0.35;
                    float amount = smoothstep(0.35, 1.0, speed) * _FlowFoam;
                    color = lerp(color, _FoamColor.rgb, saturate((streak - (0.92 - 0.35 * amount)) * 6.0) * amount);
                }

                // Transparence : nulle au contact de la berge, pleine un peu plus loin.
                float alpha = saturate(depthDiff / 0.35);
                color = MixFog(color, ComputeFogFactorZ0ToFar(i.positionCS.w));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
