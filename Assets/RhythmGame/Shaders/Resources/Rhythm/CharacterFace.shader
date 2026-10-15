Shader "Gonggam/CharacterFace"
{
    Properties
    {
        [PerRendererData] _MainTex ("Character artwork", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _SourceRect ("Base atlas bottom left XY, size ZW", Vector) = (0,0,1,1)
        _BlinkTex ("Matching closed-eye artwork", 2D) = "white" {}
        _BlinkRect ("Blink atlas bottom left XY, size ZW", Vector) = (0,0,1,1)
        _EyeA ("First eye local center XY, radius ZW", Vector) = (0,0,0,0)
        _EyeB ("Second eye local center XY, radius ZW", Vector) = (0,0,0,0)
        _BrowRect ("Preserved brow local center XY, size ZW", Vector) = (0,0,0,0)
        _MouthRect ("Mouth local center XY, size ZW", Vector) = (0,0,0,0)
        _BlinkMode ("0 Sunglasses, 1 Inside glasses, 2 Whole eyes", Float) = 0
        _Expression ("Blink, smile, mouth open, frown", Vector) = (0,0,0,0)
        _Gaze ("Horizontal gaze", Range(-1,1)) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "CharacterFace"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 localUV : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 localUV : TEXCOORD1;
                half4 mask : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            sampler2D _BlinkTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;
            float4 _SourceRect;
            float4 _BlinkRect;
            float4 _EyeA;
            float4 _EyeB;
            float4 _BrowRect;
            float4 _MouthRect;
            float _BlinkMode;
            float4 _Expression;
            float _Gaze;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.uv = v.uv;
                // UV1 follows the undeformed artwork. Features move with the head mesh.
                o.localUV = v.localUV;
                float2 pixelSize = o.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 rect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(v.vertex.xy * 2 - rect.xy - rect.zw,
                    0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return o;
            }

            float EyeMask(float2 localUV, float4 eye, float3 originalColor)
            {
                float2 p = (localUV - eye.xy) / max(eye.zw, float2(0.0001, 0.0001));
                float radius = length(p);
                float insideGlasses = 1.0 - step(1.5, _BlinkMode);
                float featherStart = lerp(0.82, 0.87, insideGlasses);
                float featherEnd = lerp(1.08, 1.02, insideGlasses);
                float mask = 1.0 - smoothstep(featherStart, featherEnd, radius);

                // Preserve the original glasses rim / brow at the edge of a lens.
                // The central dark pupil must still disappear when the eye closes.
                float darkInk = 1.0 - smoothstep(0.13, 0.34, max(originalColor.r, max(originalColor.g, originalColor.b)));
                float rim = smoothstep(0.82, 0.96, radius);
                mask *= 1.0 - insideGlasses * darkInk * rim;
                return mask * step(0.0001, min(eye.z, eye.w)) * step(0.5, _BlinkMode);
            }

            float GazeMask(float2 localUV, float4 eye)
            {
                float2 p = (localUV - eye.xy) / max(eye.zw, float2(0.0001, 0.0001));
                // Motion dies out before reaching the frame or eyelashes.
                float mask = 1.0 - smoothstep(0.42, 0.82, length(p));
                return mask * step(0.0001, min(eye.z, eye.w)) * step(0.5, _BlinkMode);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                fixed4 artwork = tex2D(_MainTex, i.uv) + _TextureSampleAdd;
                float4 expression = saturate(_Expression);
                float blink = smoothstep(0.0, 1.0, expression.x);
                float smile = expression.y * (1.0 - expression.w);
                float frown = expression.w;
                float mouthOpen = expression.z * (1.0 - frown * 0.5);
                float3 rgb = artwork.rgb;

                if (smile + frown + mouthOpen + abs(_Gaze) > 0.0)
                {
                    // Animate the existing lips, dot, or crooked mouth; never repaint them.
                    // Include the ivory character's lip/drop together in its mouth rectangle.
                    float2 mouthDelta = i.localUV - _MouthRect.xy;
                    float2 mouthPosition = mouthDelta / max(_MouthRect.zw * 0.5, float2(0.0001, 0.0001));
                    float mouthMask = 1.0 - smoothstep(0.5, 1.0, length(mouthPosition));
                    mouthMask *= step(0.0001, min(_MouthRect.z, _MouthRect.w));
                    float2 mouthScale = float2(1.0 + smile * 0.10 + mouthOpen * 0.035 - frown * 0.025,
                        1.0 + mouthOpen * 0.24 - smile * 0.035 + frown * 0.025);
                    float2 mouthOffset = mouthDelta / mouthScale - mouthDelta;
                    float cornerLift = (smile * 0.065 - frown * 0.05) * _MouthRect.w;
                    mouthOffset.y -= cornerLift * mouthPosition.x * mouthPosition.x;
                    float2 animatedLocal = i.localUV + mouthOffset * mouthMask;

                    // A small local UV displacement moves the source pupils inside fixed rims.
                    float gazeA = GazeMask(i.localUV, _EyeA);
                    float gazeB = GazeMask(i.localUV, _EyeB);
                    animatedLocal.x -= clamp(_Gaze, -1.0, 1.0) * (1.0 - blink) * 0.075
                        * (gazeA * _EyeA.z + gazeB * _EyeB.z);
                    float2 animatedUV = _SourceRect.xy + animatedLocal * _SourceRect.zw;
                    rgb = (tex2D(_MainTex, animatedUV) + _TextureSampleAdd).rgb;
                }

                if (_BlinkMode > 0.5 && blink > 0.0)
                {
                    // The registered second atlas supplies only each original eye's closed pose.
                    // Local eye masks retain the body's lighting, mouth, glasses, and accessories.
                    float eyeMask = max(EyeMask(i.localUV, _EyeA, artwork.rgb), EyeMask(i.localUV, _EyeB, artwork.rgb));
                    float2 blinkUV = _BlinkRect.xy + i.localUV * _BlinkRect.zw;
                    fixed4 closedEyes = tex2D(_BlinkTex, blinkUV);
                    float blinkCoverage = smoothstep(0.35, 0.85, closedEyes.a);
                    rgb = lerp(rgb, closedEyes.rgb, blink * eyeMask * blinkCoverage);
                }

                // A separate eyebrow missing from the blink artwork stays in its original place.
                float2 browPosition = (i.localUV - _BrowRect.xy) / max(_BrowRect.zw * 0.5, float2(0.0001, 0.0001));
                float browMask = 1.0 - smoothstep(0.75, 1.0, max(abs(browPosition.x), abs(browPosition.y)));
                browMask *= step(0.0001, min(_BrowRect.z, _BrowRect.w));
                rgb = lerp(rgb, artwork.rgb, browMask);

                // Keep original silhouette coverage even while UVs move inside the face.
                // Remove faint generated edge speckles before any Canvas fade or clipping.
                fixed4 color = fixed4(rgb, smoothstep(0.35, 0.85, artwork.a)) * i.color;
                #ifdef UNITY_UI_CLIP_RECT
                half2 clipAmount = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
                color.a *= clipAmount.x * clipAmount.y;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif
                return color;
            }
            ENDCG
        }
    }
}
