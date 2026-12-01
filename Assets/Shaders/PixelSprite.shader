Shader "SsrShort/PixelSprite"
{
    Properties
    {
        _MainTex("Texture", 2D) = "white" {}
        _Color("Color", Color) = (1, 1, 1, 1)
        _Frames("Frame Count", Float) = 1
        _Frame("Frame", Float) = 0
        _FlipX("Flip X", Float) = 0
        _FlipY("Flip Y", Float) = 0
    }

HLSLINCLUDE

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);

CBUFFER_START(UnityPerMaterial)
float4 _Color;
float _Frames;
float _Frame;
float _FlipX;
float _FlipY;
CBUFFER_END

// Sprite sheet frames are laid out horizontally.
void VertSprite(float4 position : POSITION,
                float2 texCoord : TEXCOORD0,
                out float4 outPosition : SV_Position,
                out float2 outTexCoord : TEXCOORD0)
{
    outPosition = TransformObjectToHClip(position.xyz);
    float u = _FlipX > 0.5 ? 1 - texCoord.x : texCoord.x;
    float v = _FlipY > 0.5 ? 1 - texCoord.y : texCoord.y;
    outTexCoord = float2((floor(_Frame + 0.5) + u) / _Frames, v);
}

float4 FragSprite(float4 position : SV_Position,
                  float2 texCoord : TEXCOORD0) : SV_Target
{
    float4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, texCoord) * _Color;
    clip(c.a - 0.004);
    return c;
}

ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "SpritePass"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex VertSprite
            #pragma fragment FragSprite
            ENDHLSL
        }
    }
}
