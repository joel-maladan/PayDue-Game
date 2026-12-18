Shader "PayDue/UI/SwimFish"
{
    // Versi UI (Canvas Overlay) dari efek renang ikan laut.
    // Gelombang UV-nya memakai fungsi yang SAMA persis dengan PixelLitSprite2D (PayDueSwimDeform.hlsl),
    // dikendalikan oleh UISwimFishVisual.cs. Deformasi vertex (turn/tilt) tidak dipakai di UI;
    // flip & goyang ikon sudah ditangani RectTransform.
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _Color("Tint", Color) = (1,1,1,1)

        [Header(Swim Wave)]
        _SwimWaveAmp("Swim Wave Amplitude (texel)", Float) = 0
        _SwimWavePhase("Swim Wave Phase", Float) = 0
        _SwimWaveCount("Swim Wave Count", Float) = 1
        _SwimWaveDir("Swim Wave Direction", Float) = 1
        _SwimWaveRowPhase("Swim Wave Row Phase", Float) = 0
        [MaterialToggle] _SwimPixelSnap("Swim Wave Pixel Snap", Float) = 1
        [HideInInspector] _SwimTilt("Swim Tilt (rad)", Float) = 0
        [HideInInspector] _SwimTurnScale("Swim Turn Scale", Float) = 1
        [HideInInspector] _SwimPivotWS("Swim Pivot WS", Vector) = (0,0,0,0)
        [HideInInspector] _SwimTexelSize("Texel Size (diisi script)", Vector) = (0,0,0,0)

        [Header(Hover Outline)]
        _OutlineColor("Outline Color", Color) = (1,1,1,1)
        _OutlineWidth("Outline Width (texel)", Float) = 1
        _OutlineAlpha("Outline Visible", Range(0,1)) = 0

        // Standar UI (Mask/Stencil)
        _StencilComp("Stencil Comparison", Float) = 8
        _Stencil("Stencil ID", Float) = 0
        _StencilOp("Stencil Operation", Float) = 0
        _StencilWriteMask("Stencil Write Mask", Float) = 255
        _StencilReadMask("Stencil Read Mask", Float) = 255
        _ColorMask("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip("Use Alpha Clip", Float) = 0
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
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            float _SwimWaveAmp;
            float _SwimWavePhase;
            float _SwimWaveCount;
            float _SwimWaveDir;
            float _SwimWaveRowPhase;
            float _SwimPixelSnap;
            float _SwimTilt;
            float _SwimTurnScale;
            float4 _SwimPivotWS;
            float4 _SwimTexelSize;

            fixed4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineAlpha;

            // Fungsi gelombang memakai _MainTex_TexelSize; di UI nilainya dikirim script
            // lewat _SwimTexelSize supaya pasti benar untuk sprite apa pun.
            #define _MainTex_TexelSize _SwimTexelSize
            #include "PayDueSwimDeform.hlsl"

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 SampleSprite(float2 uv)
            {
                fixed4 c = tex2D(_MainTex, uv) + _TextureSampleAdd;
                // Baris yang tergeser keluar tekstur jangan menarik piksel tepi (clamp) jadi garis
                c.a *= step(0.0, uv.y) * step(uv.y, 1.0) * step(0.0, uv.x) * step(uv.x, 1.0);
                return c;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = PayDueSwimWaveUV(IN.texcoord);
                fixed4 col = SampleSprite(uv) * IN.color;

                // Outline 1 texel di sekeliling siluet (tampil saat hover / drag)
                if (_OutlineAlpha > 0.001 && col.a < 0.5)
                {
                    float2 o = _SwimTexelSize.xy * _OutlineWidth;
                    float n = SampleSprite(uv + float2(o.x, 0)).a;
                    n = max(n, SampleSprite(uv - float2(o.x, 0)).a);
                    n = max(n, SampleSprite(uv + float2(0, o.y)).a);
                    n = max(n, SampleSprite(uv - float2(0, o.y)).a);
                    float edge = step(0.5, n) * _OutlineAlpha * IN.color.a;
                    col = lerp(col, fixed4(_OutlineColor.rgb, 1), edge);
                    col.a = max(col.a, edge * _OutlineColor.a);
                }

                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif

                col.rgb *= col.a;
                return col;
            }
            ENDCG
        }
    }
}
