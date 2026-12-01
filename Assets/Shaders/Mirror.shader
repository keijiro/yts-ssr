Shader "SsrShort/Mirror"
{
    Properties
    {
        _Tint("Tint", Color) = (0.93, 0.95, 0.98, 1)
    }

HLSLINCLUDE

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_MirrorTex);
SAMPLER(sampler_MirrorTex);
float4x4 _MirrorMatrix;

CBUFFER_START(UnityPerMaterial)
float4 _Tint;
CBUFFER_END

void VertMirror(float4 position : POSITION,
                float3 normal : NORMAL,
                out float4 outPosition : SV_Position,
                out float3 outWorld : TEXCOORD0,
                out float3 outNormal : TEXCOORD1)
{
    outWorld = TransformObjectToWorld(position.xyz);
    outPosition = TransformWorldToHClip(outWorld);
    outNormal = TransformObjectToWorldNormal(normal);
}

// Projective lookup into the reflection texture (rendered with the same,
// horizontally flipped, projection)
float4 FragMirror(float4 position : SV_Position,
                  float3 world : TEXCOORD0,
                  float3 normal : TEXCOORD1) : SV_Target
{
    float4 clip = mul(_MirrorMatrix, float4(world, 1));
    float2 uv = clip.xy / clip.w * 0.5 + 0.5;
    float3 c = SAMPLE_TEXTURE2D(_MirrorTex, sampler_MirrorTex, uv).rgb;
    return float4(c * _Tint.rgb, 1);
}

float4 FragDepth(float4 position : SV_Position,
                 float3 world : TEXCOORD0,
                 float3 normal : TEXCOORD1) : SV_Target
{
    return 0;
}

float4 FragDepthNormals(float4 position : SV_Position,
                        float3 world : TEXCOORD0,
                        float3 normal : TEXCOORD1) : SV_Target
{
    return float4(normalize(normal), 0);
}

ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "MirrorPass"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex VertMirror
            #pragma fragment FragMirror
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex VertMirror
            #pragma fragment FragDepth
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex VertMirror
            #pragma fragment FragDepthNormals
            ENDHLSL
        }
    }
}
