Shader "Hidden/SsrShort/Composite"
{
    Properties
    {
        _SourceTex("Source", 2D) = "black" {}
    }

HLSLINCLUDE

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

Texture2D _SourceTex;
SamplerState sampler_linear_clamp;
SamplerState sampler_trilinear_clamp;

float4 _SourceSize; // w, h, 1/w, 1/h
float4 _ViewRect;   // source uv: min xy, size zw
float _Shrink;
float _Sharp;
float4 _Spot;       // center xy, half size zw (source uv)
float4 _SpotParams; // corner radius (px), softness (px), dim amount

void VertBlit(uint vertexID : SV_VertexID,
              out float4 outPosition : SV_Position,
              out float2 outTexCoord : TEXCOORD0)
{
    outPosition = GetFullScreenTriangleVertexPosition(vertexID);
    outTexCoord = GetFullScreenTriangleTexCoord(vertexID);
}

// Signed distance to a rounded rectangle
float RoundRect(float2 p, float2 half, float radius)
{
    float2 q = abs(p) - (half - radius);
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - radius;
}

float4 FragComposite(float4 position : SV_Position,
                     float2 texCoord : TEXCOORD0) : SV_Target
{
    // Screen uv -> view uv (shrunk view in the middle of the screen)
    float2 v = (texCoord - 0.5) / _Shrink + 0.5;
    if (any(v < 0) || any(v > 1)) return float4(0, 0, 0, 1);

    // View uv -> source uv
    float2 s = _ViewRect.xy + v * _ViewRect.zw;

    // Crisp magnification: point sampling with an antialiased edge of one
    // screen pixel between texels
    float2 p = s * _SourceSize.xy;
    float2 seam = floor(p + 0.5);
    float2 w = max(fwidth(p), 1e-5);
    float2 sharp = (seam + clamp((p - seam) / w, -0.5, 0.5)) * _SourceSize.zw;

    float3 c = _Sharp > 0.5 ?
      _SourceTex.SampleLevel(sampler_linear_clamp, sharp, 0).rgb :
      _SourceTex.SampleGrad(sampler_trilinear_clamp, s, ddx(s), ddy(s)).rgb;

    // Spotlight: darken outside a rounded rectangle
    float2 center = _Spot.xy * _SourceSize.xy;
    float2 half = _Spot.zw * _SourceSize.xy;
    float d = RoundRect(p - center, half, min(_SpotParams.x, min(half.x, half.y)));
    float inside = 1 - smoothstep(-_SpotParams.y * 0.5, _SpotParams.y * 0.5, d);
    c *= 1 - _SpotParams.z * (1 - inside);

    return float4(c, 1);
}

ENDHLSL

    SubShader
    {
        ZTest Always ZWrite Off Cull Off Blend Off

        Pass
        {
            Name "CompositePass"
            HLSLPROGRAM
            #pragma vertex VertBlit
            #pragma fragment FragComposite
            ENDHLSL
        }
    }
}
