// Flat (unlit) shader for 3D models with transparency and an optional vertical alpha gradient.
//
// Color = Texture x Color (HDR, so it can bloom). Alpha comes from both, then the gradient.
//
// Vertical gradient: alpha goes from Bottom Alpha to Top Alpha across the model's height, measured
// along Up Axis in world space. The height is taken from the renderer's own bounds, so the gradient
// always spans the whole model, whatever its size, without tuning. Start/End (0-1 of the height)
// squeeze the fade into part of it, e.g. Start 0, End 0.3 fades only the bottom 30%.
// Up Axis defaults to -Z because this board's height runs along -Z (tiles rise toward the camera).
//
// Hide Inner Faces: a depth-only prepass so only the nearest surface of the model is drawn, making it
// look like a see-through solid instead of showing its back faces and insides. Turn it off for
// effects that should show everything (glass, holograms), or where it hides things behind it.
//
// Property names avoid URP Lit's (_SrcBlend, _DstBlend, _ZWrite, _Surface...): a material switched over
// from Lit keeps those values, and an opaque Lit material's _DstBlend of 0 (Zero) would blend with
// nothing behind it and fade to black.
Shader "Custom/FlatTransparent"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor][HDR] _BaseColor ("Color", Color) = (1, 1, 1, 1)

        [Header(Vertical Gradient)]
        [ToggleUI] _GradientEnabled ("Enabled", Float) = 1
        _GradientAxis ("Up Axis (world)", Vector) = (0, 0, -1, 0)
        _BottomAlpha ("Bottom Alpha", Range(0, 1)) = 0
        _TopAlpha ("Top Alpha", Range(0, 1)) = 1
        _GradientStart ("Start (0 = bottom)", Range(0, 1)) = 0
        _GradientEnd ("End (1 = top)", Range(0, 1)) = 1

        [Header(Rendering)]
        [ToggleUI] _HideInnerFaces ("Hide Inner Faces", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(AlphaBlend, 10, Additive, 1)] _FlatBlendMode ("Blend Mode", Float) = 10
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _GradientEnabled;
            float4 _GradientAxis;
            float _BottomAlpha;
            float _TopAlpha;
            float _GradientStart;
            float _GradientEnd;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
        };

        Varyings vert(Attributes input)
        {
            Varyings output;
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            return output;
        }

        // 0 at the bottom of the model's bounds, 1 at the top, measured along the up axis. False when the
        // renderer's bounds came through empty, so the gradient is skipped instead of slicing the model at
        // the world origin.
        bool TryGetHeightInBounds(float3 positionWS, out float height01)
        {
            float axisLength = length(_GradientAxis.xyz);
            float3 up = axisLength > 1e-5 ? _GradientAxis.xyz / axisLength : float3(0, 0, -1);

            float3 boundsCentre = (unity_RendererBounds_Min.xyz + unity_RendererBounds_Max.xyz) * 0.5;
            float3 boundsExtents = (unity_RendererBounds_Max.xyz - unity_RendererBounds_Min.xyz) * 0.5;
            float halfHeight = dot(boundsExtents, abs(up));

            height01 = (dot(positionWS - boundsCentre, up) + halfHeight) / max(2.0 * halfHeight, 1e-5);
            return halfHeight > 1e-5;
        }

        half4 FlatColor(Varyings input)
        {
            half4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

            float height01;
            if (_GradientEnabled > 0.5 && TryGetHeightInBounds(input.positionWS, height01))
            {
                float t = saturate((height01 - _GradientStart) / max(_GradientEnd - _GradientStart, 1e-5));
                color.a *= lerp(_BottomAlpha, _TopAlpha, t);
            }

            return color;
        }

        half4 fragColor(Varyings input) : SV_Target
        {
            return FlatColor(input);
        }

        half4 fragDepth(Varyings input) : SV_Target
        {
            // Fully faded parts mustn't hide what's behind them.
            clip(FlatColor(input).a - 0.002);
            return 0;
        }
        ENDHLSL

        // Depth-only prepass for Hide Inner Faces. Its tag (SRPDefaultUnlit) is drawn before UniversalForward
        // for each object, so the colour pass below only keeps the nearest surface.
        Pass
        {
            Name "HideInnerFaces"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ZWrite [_HideInnerFaces]
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            ENDHLSL
        }

        // Colour pass for the game's 3dRenderer.
        Pass
        {
            Name "Flat"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha [_FlatBlendMode]
            ZWrite Off
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragColor
            ENDHLSL
        }

        // Same colour pass for Renderer2D, the URP default (Scene view, previews).
        Pass
        {
            Name "Flat2D"
            Tags { "LightMode" = "Universal2D" }

            Blend SrcAlpha [_FlatBlendMode]
            ZWrite Off
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragColor
            ENDHLSL
        }
    }

    Fallback Off
}
