// Stacked chevrons (>>>>) that scroll along a strip. Made for arrow bodies.
//
// Sizes are in WORLD UNITS, so scaling or resizing the object never stretches the chevrons:
// a longer strip shows more of them, a wider strip shows longer arms at the same angle.
// The world size of the strip is worked out per pixel from screen-space derivatives, so it
// needs no script and works with scaled transforms, batched sprites and LineRenderers alike
// (LineRenderer Texture Mode no longer matters).
//
// Length Axis: U for a LineRenderer or a sprite pointing right, V for a sprite pointing up.
// Tints by vertex color (LineRenderer start/end color, SpriteRenderer.color) and multiplies
// by the sprite texture, so a shaped sprite still masks the chevrons.
Shader "Custom/ChevronArrow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        // HDR so the picker allows intensity above 1 (vertex colors can't exceed 1). Needs an HDR
        // camera to survive, and bloom on the camera that draws this to look like a glow.
        [HDR] _Color ("Chevron Color", Color) = (1, 1, 1, 1)
        _BackgroundColor ("Gap Color", Color) = (1, 1, 1, 0)

        [Header(Layout)]
        [Enum(U, 0, V, 1)] _Axis ("Length Axis", Float) = 0
        [ToggleUI] _Flip ("Flip Direction", Float) = 0
        _Spacing ("Spacing (world units)", Float) = 0.3
        _Thickness ("Thickness (fraction of spacing)", Range(0.02, 1)) = 0.35
        _Slope ("Arm Slope (1 = 45 degrees)", Range(-10, 10)) = 1

        [Header(Motion)]
        _Speed ("Speed (spacings per second)", Float) = 1.5

        [Header(Fade)]
        _TailFade ("Tail Fade Length (world units)", Float) = 0

        [Header(Depth)]
        // Always draws it over opaque 3D meshes (the tiles' Obj), which write depth and so ignore Order
        // in Layer. Transparent sprites, entities included, still sort by Order in Layer.
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test", Float) = 4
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

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest [_ZTest]

        Pass
        {
            // No LightMode tag on purpose (= SRPDefaultUnlit): both 3dRenderer and Renderer2D draw it.
            // The URP asset's default renderer is Renderer2D, which skips "UniversalForward" passes,
            // so a tagged pass would vanish in the Scene view and in cameras on the default renderer.
            Name "ChevronUnlit"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                half4 _BackgroundColor;
                float _Axis;
                float _Flip;
                float _Spacing;
                float _Thickness;
                float _Slope;
                float _Speed;
                float _TailFade;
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
                float3 positionWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            // World-space length of one UV unit along U and along V.
            // On a flat triangle world position is an affine function of UV, so the screen-space
            // derivatives of both give dWorld/dUV exactly: solve [dP/dx; dP/dy] = J * [dP/du; dP/dv].
            // Reads no transform, so it holds for batched sprites and world-space LineRenderers.
            float2 WorldUnitsPerUV(float3 positionWS, float2 uv)
            {
                float3 dPdx = ddx(positionWS);
                float3 dPdy = ddy(positionWS);
                float2 dUVdx = ddx(uv);
                float2 dUVdy = ddy(uv);

                float det = dUVdx.x * dUVdy.y - dUVdx.y * dUVdy.x;
                float invDet = 1.0 / max(abs(det), 1e-20); // sign is irrelevant: only lengths are used

                float3 dPdu = (dPdx * dUVdy.y - dPdy * dUVdx.y) * invDet;
                float3 dPdv = (dPdy * dUVdx.x - dPdx * dUVdy.x) * invDet;
                return float2(length(dPdu), length(dPdv));
            }

            half4 frag(Varyings input) : SV_Target
            {
                bool alongV = _Axis > 0.5;
                float2 worldPerUV = WorldUnitsPerUV(input.positionWS, input.uv);

                float alongUV = alongV ? input.uv.y : input.uv.x;
                float acrossUV = alongV ? input.uv.x : input.uv.y;
                float alongScale = alongV ? worldPerUV.y : worldPerUV.x;
                float acrossScale = alongV ? worldPerUV.x : worldPerUV.y;

                // Distances in world units: along the strip from its UV origin, and sideways from its centre line.
                float alongWorld = alongUV * alongScale;
                float fromCentreWorld = abs(acrossUV - 0.5) * acrossScale;

                // Pattern phase in chevron spacings. Arms trail the tip by _Slope per unit sideways,
                // which bends each band into a ">" pointing forward.
                float spacing = max(_Spacing, 1e-4);
                float direction = _Flip > 0.5 ? -1.0 : 1.0;
                float phase = (direction * alongWorld + fromCentreWorld * _Slope) / spacing
                            - _Time.y * _Speed;

                // Anti-aliased band around each integer phase.
                float distToBand = abs(frac(phase + 0.5) - 0.5);
                float aa = max(fwidth(phase), 1e-4);
                float coverage = saturate((_Thickness * 0.5 - distToBand) / aa + 0.5);

                // Blend gap -> chevron in premultiplied space so edges don't pick up the gap's RGB.
                half4 bg = _BackgroundColor;
                half4 fg = _Color;
                half alpha = lerp(bg.a, fg.a, coverage);
                half3 rgb = lerp(bg.rgb * bg.a, fg.rgb * fg.a, coverage) / max(alpha, 1e-4);
                half4 col = half4(rgb, alpha);

                col *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;

                if (_TailFade > 0.0)
                {
                    // Tail is UV 0 along the strip (UV 1 when flipped, which assumes 0..1 UVs like a sprite).
                    float fromTailWorld = (_Flip > 0.5 ? (1.0 - alongUV) : alongUV) * alongScale;
                    col.a *= saturate(fromTailWorld / _TailFade);
                }

                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
