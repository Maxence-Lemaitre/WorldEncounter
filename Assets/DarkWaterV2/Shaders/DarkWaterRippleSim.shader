// Hidden/DarkWater/RippleSim : équation d'onde 2D (ping-pong via Graphics.Blit).
// Texture d'état : R = hauteur actuelle, G = hauteur précédente.
Shader "Hidden/DarkWater/RippleSim"
{
    Properties { _MainTex ("State", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float2 _ShiftUV;      // déplacement de la fenêtre (en UV) depuis la dernière étape
            float _Texel;         // 1 / résolution
            float _WaveC2;        // c² (stable si <= 0.5)
            float _Damping;       // ~0.985
            float _EmitCount;
            float4 _Emit[8];      // uvx, uvy, rayon (UV), force

            float4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv + _ShiftUV;
                float2 c = tex2D(_MainTex, uv).rg;
                float sum4 = tex2D(_MainTex, uv + float2(_Texel, 0)).r + tex2D(_MainTex, uv - float2(_Texel, 0)).r
                           + tex2D(_MainTex, uv + float2(0, _Texel)).r + tex2D(_MainTex, uv - float2(0, _Texel)).r;

                float next = (2.0 * c.r - c.g + _WaveC2 * (sum4 - 4.0 * c.r)) * _Damping;

                for (int k = 0; k < 8; k++)
                {
                    if (k >= (int)_EmitCount) break;
                    float2 d = i.uv - _Emit[k].xy;
                    float r = max(_Emit[k].z, 1e-5);
                    next += _Emit[k].w * exp(-dot(d, d) / (r * r));
                }
                next = clamp(next, -1.0, 1.0);
                return float4(next, c.r, 0, 1);
            }
            ENDCG
        }
    }
}
