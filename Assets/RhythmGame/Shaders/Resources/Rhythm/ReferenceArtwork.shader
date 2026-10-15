Shader "Gonggam/ReferenceArtwork"
{
    Properties
    {
        [PerRendererData] _MainTex ("Artwork", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Mode ("0 Artwork, 1 Neon, 2 Pause, 3 Foreground, 4 Floor, 5 Bodies, 6 Stage", Float) = 0
        _LaneOpacity ("Lane floor opacity", Range(0, 1)) = 0.65
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "ReferenceCharacterMask.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 localUV : TEXCOORD1; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 localUV : TEXCOORD1; };
            sampler2D _MainTex;
            fixed4 _Color;
            float _Mode;
            float _LaneOpacity;
            void ReferenceLaneEdges(float y, out float4 a, out float2 b)
            {
                // Match the measured lane boundaries used by touch input.
                if (y <= 200.0)
                {
                    a = lerp(float4(824,829,834,839), float4(677,743,805,867), y / 200.0);
                    b = lerp(float2(844,849), float2(928,992), y / 200.0);
                }
                else if (y <= 400.0)
                {
                    a = lerp(float4(677,743,805,867), float4(516,650,771,899), (y - 200.0) / 200.0);
                    b = lerp(float2(928,992), float2(1020,1153), (y - 200.0) / 200.0);
                }
                else if (y <= 654.0)
                {
                    a = lerp(float4(516,650,771,899), float4(293,524,727,941), (y - 400.0) / 254.0);
                    b = lerp(float2(1020,1153), float2(1144,1375), (y - 400.0) / 254.0);
                }
                else if (y <= 800.0)
                {
                    a = lerp(float4(293,524,727,941), float4(158,451,708,961), (y - 654.0) / 146.0);
                    b = lerp(float2(1144,1375), float2(1212,1505), (y - 654.0) / 146.0);
                }
                else
                {
                    a = lerp(float4(158,451,708,961), float4(25,380,685,983), (y - 800.0) / 141.0);
                    b = lerp(float2(1212,1505), float2(1281,1632), (y - 800.0) / 141.0);
                }
            }
            fixed4 ReferenceLaneFloor(float2 pixel, fixed4 artwork, fixed4 tint)
            {
                float4 a;
                float2 b;
                ReferenceLaneEdges(pixel.y, a, b);
                float span = b.y - a.x;
                a.y = a.x + span * 0.16;
                a.z = a.x + span * 0.32;
                a.w = a.x + span * 0.68;
                b.x = a.x + span * 0.84;
                // Flat muted colours avoid reintroducing the neon rails baked into the source texture.
                float3 floorColour = float3(0.015, 0.14, 0.08);
                if (pixel.x >= a.y) floorColour = float3(0.012, 0.07, 0.18);
                if (pixel.x >= a.z) floorColour = float3(0.12, 0.105, 0.055);
                if (pixel.x >= a.w) floorColour = float3(0.15, 0.015, 0.18);
                if (pixel.x >= b.x) floorColour = float3(0.20, 0.09, 0.015);
                float floorAlpha = _LaneOpacity * tint.a * step(a.x, pixel.x) * step(pixel.x, b.y);

                // Keep only the horizontal judgement line from the artwork, over the translucent floor.
                float lineAlpha = (1.0 - smoothstep(1.5, 5.0, abs(pixel.y - 654.0)));
                artwork.rgb = pixel.x >= a.z && pixel.x < a.w ? float3(1, 0.84, 0.28) : floorColour * 3 + 0.24;
                float alpha = lineAlpha + floorAlpha * (1.0 - lineAlpha);
                float3 rgb = (artwork.rgb * lineAlpha + floorColour * tint.rgb * floorAlpha * (1.0 - lineAlpha))
                    / max(alpha, 0.0001);
                return fixed4(rgb, alpha);
            }
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.localUV = v.localUV;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv) * i.color;
                if (_Mode > 0.5 && _Mode < 1.5)
                {
                    // Keep the source's luminous note pixels; discard the baked dark lane around them.
                    float brightness = max(c.r, max(c.g, c.b));
                    c.a *= smoothstep(0.18, 0.65, brightness);
                }
                if (_Mode > 1.5 && _Mode < 2.5)
                    c.a *= 1.0 - smoothstep(0.48, 0.50, length(i.localUV - 0.5));
                if (_Mode > 2.5 && _Mode < 3.5)
                {
                    float bright = max(c.r, max(c.g, c.b));
                    c.a *= ReferenceCharacterAlpha(float2(i.uv.x * 1672.0, (1.0 - i.uv.y) * 941.0), bright);
                }
                if (_Mode > 3.5 && _Mode < 4.5)
                    c = ReferenceLaneFloor(float2(i.uv.x * 1672.0, (1.0 - i.uv.y) * 941.0), c, i.color);
                if (_Mode > 4.5 && _Mode < 5.5)
                    c.a *= ReferenceBodyAlpha(float2(i.uv.x * 1672.0, (1.0 - i.uv.y) * 941.0));
                if (_Mode > 5.5)
                {
                    float bright = max(c.r, max(c.g, c.b));
                    c.a *= ReferenceStationaryStageAlpha(float2(i.uv.x * 1672.0, (1.0 - i.uv.y) * 941.0), bright);
                }
                return c;
            }
            ENDCG
        }
    }
}
