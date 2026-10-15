Shader "Gonggam/TitleStage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Approved title artwork", 2D) = "white" {}
        _CleanStageTex ("Text-free floor plate", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _AnimationTime ("Animation clock", Float) = 0
        _Backdrop ("Warm stage surround", Float) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 localPosition : TEXCOORD1; };
            sampler2D _MainTex, _CleanStageTex;
            fixed4 _Color;
            float _AnimationTime, _Backdrop;
            float4 _ClipRect;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                o.localPosition = v.vertex.xy;
                return o;
            }
            float Box(float2 p, float2 lo, float2 hi, float feather)
            {
                float2 f = smoothstep(lo, lo + feather, p) * (1 - smoothstep(hi - feather, hi, p));
                return f.x * f.y;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                #ifdef UNITY_UI_CLIP_RECT
                i.color.a *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif
                if (_Backdrop > .5)
                {
                    // An unobtrusive theatre-colour surround never duplicates faces in the margins.
                    float warmth = pow(saturate(1 - length((i.uv - .5) * float2(1.1, 1.4))), 2);
                    float3 velvet = float3(.016, .005, .004) + float3(.030, .012, .008) * warmth;
                    return fixed4(velvet, 1) * i.color;
                }
                // A static, text-free floor patch removes the baked lettering. Sample both
                // images at the original UV: no time, text scale or deformation affects it.
                // Outside this small patch every original artwork pixel is preserved.
                float cleanup = Box(i.uv, float2(.405, .068), float2(.592, .128), .005);
                fixed4 art = lerp(tex2D(_MainTex, i.uv), tex2D(_CleanStageTex, i.uv), cleanup);
                // Highlight the original cream logo, without redrawing or moving its pixels.
                float logo = Box(i.uv, float2(.285, .64), float2(.72, .80), .018);
                float cream = smoothstep(.48, .83, min(art.r, min(art.g, art.b)));
                float sweep = frac(_AnimationTime / 7.5) * 1.4 - .2;
                float gleam = pow(saturate(1 - abs(i.uv.x + i.uv.y * .12 - sweep) / .07), 3);
                art.rgb += float3(1, .86, .57) * gleam * logo * cream * .17;
                return art * i.color;
            }
            ENDCG
        }
    }
}
