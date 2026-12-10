// Unlit sprite shader whose tint can go brighter than white (HDR), so sprites can trigger bloom.
//
// SpriteRenderer.color can't exceed 1, so the extra brightness comes from the material's
// HDR Tint: open its color picker and raise Intensity. Final color =
// sprite texture x SpriteRenderer.color x Tint. Sprites that need different intensities
// need different materials (or a MaterialPropertyBlock setting _Color).
//
// Values above 1 only survive on an HDR camera, and they look like a glow only where bloom
// runs on the camera that draws the sprite.
Shader "Custom/SpriteHDR"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
        [Enum(AlphaBlend, 10, Additive, 1)] _DstBlend ("Blend Mode", Float) = 10
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Blend SrcAlpha [_DstBlend]
        Cull Off
        ZWrite Off

        Pass
        {
            // No LightMode tag on purpose (= SRPDefaultUnlit) so both 3dRenderer and Renderer2D
            // (the URP default, used by the Scene view) draw it.
            Name "SpriteHDR"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
