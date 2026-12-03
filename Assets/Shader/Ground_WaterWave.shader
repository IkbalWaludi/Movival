// Shader gelombang air subtle untuk Ground_Generator_Zone.
// Letakkan file ini di folder Assets mana saja. Script akan menemukannya otomatis di Editor
// (field "Wave Shader"), atau bisa di-drag manual supaya ikut ter-build.
//
// Efek (semua dihitung di world space, jadi menyambung mulus antar tile):
//  1. Distorsi UV halus (riak) - amplitudenya kecil dan memudar ke 0 di batas sel supaya tidak ada sambungan terlihat.
//  2. Kilau (shimmer) lembut yang bergerak.
//  3. Garis pantai maju-mundur pelan (hanya di piksel dengan alpha sebagian, jadi air dalam dan pasir tidak terpengaruh).
//
// Unlit, Built-in RP. Juga jalan di URP 2D sebagai shader unlit (tidak menerima Light 2D).
Shader "Ground/WaterWave"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)

        // Diisi oleh script (Ground_Generator_Zone)
        _GridOrigin ("Grid Origin (world xy)", Vector) = (0,0,0,0)
        _CellSize ("Cell Size (world xy)", Vector) = (1,1,0,0)
        _WaveAmp ("Wave Amplitude (sel)", Float) = 0.015
        _WaveFreq ("Wave Frequency (per sel)", Float) = 1.2
        _WaveSpeed ("Wave Speed", Float) = 0.5
        _Shimmer ("Shimmer Strength", Float) = 0.08
        _ShoreWave ("Shore Wave Amount", Float) = 0.12
        _EdgeFade ("Edge Fade (sel)", Float) = 0.12
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _RendererColor;
            float4 _Flip;

            float4 _GridOrigin;
            float4 _CellSize;
            float _WaveAmp;
            float _WaveFreq;
            float _WaveSpeed;
            float _Shimmer;
            float _ShoreWave;
            float _EdgeFade;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 wp : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float4 vpos = float4(v.vertex.xy * _Flip.xy, v.vertex.z, 1.0); // flipX/flipY SpriteRenderer
                o.pos = UnityObjectToClipPos(vpos);
                o.wp = mul(unity_ObjectToWorld, vpos).xy;
                o.uv = v.uv;
                o.color = v.color * _Color * _RendererColor;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                const float tau = 6.2831853;

                float2 wp = i.wp;
                float2 cs = max(_CellSize.xy, float2(1e-4, 1e-4));
                float2 cp = (wp - _GridOrigin.xy) / cs;   // koordinat dalam satuan sel
                float ph = _Time.y * _WaveSpeed * 2.0;     // fase waktu

                // Redam distorsi di batas sel supaya sambungan antar tile tetap rapi
                float2 fr = frac(cp);
                float edge = min(min(fr.x, 1.0 - fr.x), min(fr.y, 1.0 - fr.y));
                float mask = smoothstep(0.0, max(_EdgeFade, 0.001), edge);

                // Riak: dua lapis sinus dengan arah berbeda
                float2 off;
                off.x = sin(cp.y * _WaveFreq * tau + ph) + 0.5 * sin((cp.x + cp.y) * _WaveFreq * tau * 0.7 - ph * 1.3);
                off.y = sin(cp.x * _WaveFreq * tau * 0.8 - ph * 0.9) + 0.5 * sin((cp.x - cp.y) * _WaveFreq * tau * 0.6 + ph * 1.1);

                // Offset dunia (world) -> offset UV, memakai turunan layar. Otomatis benar untuk tile yang di-flip.
                float2 woff = off * _WaveAmp * mask * cs;
                float2 dwx = ddx(wp);
                float2 dwy = ddy(wp);
                float2 dux = ddx(i.uv);
                float2 duy = ddy(i.uv);
                float det = dwx.x * dwy.y - dwy.x * dwx.y;

                float2 uvOff = float2(0.0, 0.0);
                if (abs(det) > 1e-10)
                {
                    float2 q = float2(dwy.y * woff.x - dwy.x * woff.y,
                                      -dwx.y * woff.x + dwx.x * woff.y) / det;
                    uvOff = dux * q.x + duy * q.y;
                }

                fixed4 c = tex2D(_MainTex, i.uv + uvOff) * i.color;

                // Kilau lembut yang bergerak
                float s1 = sin(cp.x * _WaveFreq * 7.0 + ph * 1.4 + sin(cp.y * _WaveFreq * 3.0 - ph));
                float s2 = sin(cp.y * _WaveFreq * 6.0 - ph * 1.1 + cos(cp.x * _WaveFreq * 2.5 + ph * 0.8));
                float sparkle = smoothstep(0.6, 1.0, s1 * s2 * 0.5 + 0.5);
                c.rgb = lerp(c.rgb, float3(1.0, 1.0, 1.0), saturate(_Shimmer * sparkle) * c.a);

                // Garis pantai maju-mundur: hanya memengaruhi alpha sebagian (mid = 1 di alpha 0.5, 0 di alpha 0 atau 1)
                float a = c.a;
                float mid = 4.0 * a * (1.0 - a);
                float lap = sin(ph * 0.9 + (cp.x * 0.8 + cp.y * 0.6) * _WaveFreq * 2.0);
                c.a = saturate(a + lap * _ShoreWave * mid);

                return c;
            }
            ENDCG
        }
    }

    Fallback "Sprites/Default"
}
