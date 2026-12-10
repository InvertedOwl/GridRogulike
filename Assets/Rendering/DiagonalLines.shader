// Diagonal stripes laid out in WORLD space on the board's XY plane (the hex grid's plane;
// height is on Z). Because the pattern belongs to the world, not the sprite:
//   - it never stretches when the object is scaled,
//   - stripes on neighbouring tiles line up into one continuous pattern.
// Tints by vertex color (SpriteRenderer.color) and multiplies by the sprite texture, so the
// sprite's shape masks the stripes. Line Color is HDR, so it can go brighter than white for bloom.
Shader "Custom/DiagonalLines"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        [HDR] _Color ("Line Color", Color) = (1, 1, 1, 1)
        _BackgroundColor ("Gap Color", Color) = (1, 1, 1, 0)

        [Header(Layout)]
        _Spacing ("Spacing (world units)", Float) = 0.12
        _Thickness ("Thickness (fraction of spacing)", Range(0.02, 1)) = 0.4
        _Angle ("Angle (degrees)", Range(-180, 180)) = 45

        [Header(Motion)]
        _Speed ("Scroll Speed (spacings per second)", Float) = 0

        [Header(Blending)]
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
            Name "DiagonalLines"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _BackgroundColor;
                float _Spacing;
                float _Thickness;
                float _Angle;
                float _Speed;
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
                float2 boardPos : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.boardPos = positionWS.xy;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Distance across the stripes, in spacings. Stripes run along _Angle (0 = horizontal,
                // 45 = "/"), so measure along their normal.
                float angle = radians(_Angle);
                float2 acrossStripes = float2(-sin(angle), cos(angle));
                float phase = dot(input.boardPos, acrossStripes) / max(_Spacing, 1e-4) - _Time.y * _Speed;

                // Anti-aliased band around each integer phase.
                float distToStripe = abs(frac(phase + 0.5) - 0.5);
                float aa = max(fwidth(phase), 1e-4);
                float coverage = saturate((_Thickness * 0.5 - distToStripe) / aa + 0.5);
                // When stripes get thinner than ~2 pixels (zoomed out), fade to their average
                // coverage instead of shimmering.
                coverage = lerp(coverage, _Thickness, saturate(aa * 2.0 - 1.0));

                // Blend gap -> stripe in premultiplied space so edges don't pick up the gap's RGB.
                half4 bg = _BackgroundColor;
                half4 fg = _Color;
                half alpha = lerp(bg.a, fg.a, coverage);
                half3 rgb = lerp(bg.rgb * bg.a, fg.rgb * fg.a, coverage) / max(alpha, 1e-4);

                return half4(rgb, alpha) * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
