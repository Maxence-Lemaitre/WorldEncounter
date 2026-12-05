// Ciel jour/nuit : deux panoramas équirectangulaires fondus l'un dans l'autre (_Blend : 0 = jour, 1 = nuit).
// Sous l'horizon (et sur une bande au-dessus), le ciel prend la couleur de la brume : la jonction avec le terrain
// lointain est donc invisible, quelle que soit la texture.
Shader "EasyTerrain/DayNightSkybox"
{
    Properties
    {
        [NoScaleOffset] _DayTex("Jour (panorama)", 2D) = "grey" {}
        [NoScaleOffset] _NightTex("Nuit (panorama)", 2D) = "black" {}
        _Blend("Fondu jour -> nuit", Range(0, 1)) = 0
        _DayTint("Teinte jour", Color) = (1, 1, 1, 1)
        _NightTint("Teinte nuit", Color) = (1, 1, 1, 1)
        _DayExposure("Exposition jour", Range(0, 4)) = 1
        _NightExposure("Exposition nuit", Range(0, 4)) = 1
        _Rotation("Rotation (degrés)", Range(0, 360)) = 0
        _HazeHeight("Hauteur de la brume d'horizon", Range(0.01, 0.6)) = 0.14
        _HazeStrength("Force de la brume d'horizon", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            Name "DayNightSkybox"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_DayTex);   SAMPLER(sampler_DayTex);
            TEXTURE2D(_NightTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _DayTint, _NightTint;
                float _Blend, _DayExposure, _NightExposure, _Rotation, _HazeHeight, _HazeStrength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            // Panorama équirectangulaire : u = azimut (0.5 = +Z), v = élévation (1 = zénith).
            // Les dérivées sont calculées sans la couture de u (sinon un trait apparaît à l'arrière du ciel).
            half3 SamplePano(TEXTURE2D_PARAM(tex, samp), float3 d)
            {
                float u = atan2(d.x, d.z) * (0.5 / PI) + 0.5;
                float v = asin(clamp(d.y, -1.0, 1.0)) / PI + 0.5;
                float2 uvA = float2(u, v);
                float2 uvB = float2(frac(u + 0.5), v);
                float2 dxA = ddx(uvA), dyA = ddy(uvA), dxB = ddx(uvB), dyB = ddy(uvB);
                bool useB = abs(dxB.x) + abs(dyB.x) < abs(dxA.x) + abs(dyA.x);
                return SAMPLE_TEXTURE2D_GRAD(tex, samp, uvA, useB ? dxB : dxA, useB ? dyB : dyA).rgb;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float s, c;
                sincos(radians(_Rotation), s, c);
                d = float3(d.x * c - d.z * s, d.y, d.x * s + d.z * c);

                half3 col = 0;
                if (_Blend < 0.999)
                    col += SamplePano(TEXTURE2D_ARGS(_DayTex, sampler_DayTex), d) * _DayTint.rgb * _DayExposure * (1.0 - _Blend);
                if (_Blend > 0.001)
                    col += SamplePano(TEXTURE2D_ARGS(_NightTex, sampler_DayTex), d) * _NightTint.rgb * _NightExposure * _Blend;

                float haze = (1.0 - smoothstep(0.0, 1.0, saturate(d.y / _HazeHeight))) * _HazeStrength;
                col = lerp(col, unity_FogColor.rgb, haze);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
