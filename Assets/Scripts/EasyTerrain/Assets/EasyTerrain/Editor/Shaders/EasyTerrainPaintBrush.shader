// Pinceaux GPU d'Easy Terrain : relief (monter/descendre, lisser, aplatir) et alpha d'une couche de texture.
// Utilisé avec TerrainPaintUtility / PaintContext : le pinceau est un cercle à bord doux calculé ici, sans texture de brush.
// Passes : 0 = monter/descendre (_Amount signé), 1 = aplatir, 2 = lisser, 3 = alpha de couche (avec masque optionnel).
Shader "Hidden/EasyTerrain/PaintBrush"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
        _MaskTex ("Masque (taches)", 2D) = "white" {}
        _Amount ("Delta (unités heightmap)", Float) = 0
        _Target ("Hauteur cible (unités heightmap)", Float) = 0
        _Strength ("Force", Float) = 0.5
        _UseMask ("Utiliser le masque", Float) = 0
        _MaxHeight ("Hauteur max heightmap", Float) = 0.5
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #include "TerrainTool.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _MaskTex;
    float _Amount;
    float _Target;
    float _Strength;
    float _UseMask;
    float _MaxHeight;

    // 1 au centre, 0 au bord, 0 hors du disque.
    float BrushFalloff(float2 brushUV)
    {
        float inside = all(saturate(brushUV) == brushUV) ? 1.0 : 0.0;
        float d = length(brushUV * 2.0 - 1.0);
        return (1.0 - smoothstep(0.0, 1.0, d)) * inside;
    }

    float SampleHeight(float2 uv)
    {
        return UnpackHeightmap(tex2D(_MainTex, uv));
    }

    float4 FragRaise(v2f_img i) : SV_Target
    {
        float falloff = BrushFalloff(PaintContextUVToBrushUV(i.uv));
        float h = clamp(SampleHeight(i.uv) + _Amount * falloff, 0.0, _MaxHeight);
        return PackHeightmap(h);
    }

    float4 FragFlatten(v2f_img i) : SV_Target
    {
        float falloff = BrushFalloff(PaintContextUVToBrushUV(i.uv));
        float h = SampleHeight(i.uv);
        h = lerp(h, _Target, saturate(falloff * _Strength * 0.5));
        return PackHeightmap(clamp(h, 0.0, _MaxHeight));
    }

    float4 FragSmooth(v2f_img i) : SV_Target
    {
        float falloff = BrushFalloff(PaintContextUVToBrushUV(i.uv));
        float h = SampleHeight(i.uv);
        float2 t = _MainTex_TexelSize.xy;
        float sum = 0.0;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                sum += SampleHeight(i.uv + float2(dx, dz) * t);
        h = lerp(h, sum / 9.0, saturate(falloff * _Strength));
        return PackHeightmap(h);
    }

    float4 FragLayer(v2f_img i) : SV_Target
    {
        float2 brushUV = PaintContextUVToBrushUV(i.uv);
        float falloff = BrushFalloff(brushUV);
        float mask = _UseMask > 0.5 ? tex2D(_MaskTex, brushUV).r : 1.0;
        float a = tex2D(_MainTex, i.uv).r;
        a = saturate(a + falloff * _Strength * mask);
        return float4(a, a, a, a);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragRaise
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragFlatten
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragSmooth
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragLayer
            ENDCG }
    }
    Fallback Off
}
