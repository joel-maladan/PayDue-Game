Shader "PayDue/Hub/AlienSea"
{
    // Laut planet asing (OutsideShop), pixel art prosedural, gaya pantai pastel:
    //   horizon teal pekat -> zona ombak pecah (teal vs mint bergelombang) -> renda buih putih ->
    //   air dangkal mint dengan pasir tembus -> bibir buih yang maju-mundur (easing) -> pasir basah pink -> pasir kering.
    // Mode _Foreground = 1: air samping di bawah dermaga (permukaan bergelombang + puncak buih + teal dalam).
    //   _Overlay = 1: lapisan kaca semi-transparan di depan tiang dermaga + buih di garis air tiap tiang.
    // Mode belakang _OpenSea = 1: laut lepas penuh ombak tanpa pantai, bisa dipecah jadi pita parallax (_StripPx).
    // Atas quad = horizon/permukaan. Semua ukuran dalam piksel quad (_SizePx = ukuran * 32).
    Properties
    {
        [HideInInspector] _MainTex("Sprite", 2D) = "white" {}
        _SizePx("Ukuran Quad (px)", Vector) = (960, 64, 0, 0)
        [Toggle] _Foreground("Air Depan (samping)", Float) = 0

        [Header(Warna Air)]
        _Teal("Teal Horizon", Color) = (0.090, 0.533, 0.600, 1)
        _TealLight("Teal Terang (serpih)", Color) = (0.180, 0.643, 0.690, 1)
        _TealDeep("Teal Dalam (mode depan)", Color) = (0.063, 0.420, 0.490, 1)
        _MintMid("Mint Tengah (tepi ombak)", Color) = (0.690, 0.882, 0.788, 1)
        _Mint("Mint", Color) = (0.800, 1.0, 0.827, 1)
        _MintLight("Mint Terang", Color) = (0.867, 1.0, 0.886, 1)
        _Foam("Buih", Color) = (1.0, 1.0, 1.0, 1)
        _SandThrough("Pasir Tembus Air", Color) = (0.859, 0.894, 0.812, 1)

        [Header(Ombak)]
        _WaveRows("Jumlah Baris Ombak", Float) = 5
        _WaveSpeed("Kecepatan Ombak ke Pantai", Float) = 0.07
        _WaveWobblePx("Liuk Ombak (px)", Float) = 2.5
        _TealZone("Batas Teal (0..1 dari horizon)", Range(0, 1)) = 0.3
        _BreakZone("Batas Ombak Pecah", Range(0, 1)) = 0.55
        _LaceAmount("Kepadatan Renda Buih", Range(0, 1)) = 0.6
        _LaceCellPx("Ukuran Sel Renda (px) x,y", Vector) = (30, 8, 0, 0)
        _FpsStep("Langkah Animasi (fps)", Float) = 12

        [Header(Laut Lepas  mode belakang)]
        [Toggle] _OpenSea("Laut Lepas (tanpa pantai)", Float) = 1
        _StripPx("Pita Parallax: offset atas, tinggi total (px)", Vector) = (0, 0, 0, 0)

        [Header(Bibir Pantai  mode belakang bila bukan laut lepas)]
        _ShorePx("Garis Pantai Surut (px dari atas)", Float) = 42
        _ShoreSwingPx("Jangkauan Ombak Naik (px)", Float) = 5
        _LapPeriod("Periode Ombak (detik)", Float) = 5.5
        _Sand("Pasir Kering", Color) = (0.980, 0.769, 0.749, 1)
        _SandSpeck("Bintik Pasir", Color) = (0.973, 0.682, 0.784, 1)
        _WetSand("Pasir Basah", Color) = (0.973, 0.682, 0.784, 1)
        _WetEdge("Garis Basah", Color) = (0.906, 0.435, 0.576, 1)

        [Header(Permukaan  mode depan)]
        _SurfaceWavePx("Tinggi Gelombang Permukaan (px)", Float) = 2
        _CrestPx("Tebal Puncak Mint (px)", Float) = 6
        [Toggle] _Overlay("Lapisan Kaca (di depan tiang)", Float) = 0
        _GlassAlpha("Alpha Kaca: dekat permukaan, dasar", Vector) = (0.45, 0.95, 0, 0)
        _PostPx("Tiang Dermaga x (px quad, -999 = tidak ada)", Vector) = (-999, -999, -999, -999)
        _PostHalfPx("Setengah Lebar Tiang (px)", Float) = 4

        [Header(Kilau dan Kabut)]
        _GlintU("Kolom Kilau (uv x)", Float) = 0.7
        _GlintColor("Kilau (HDR)", Color) = (1.8, 1.35, 1.25, 1)
        _GlintWidthPx("Lebar Kolom (px) atas,bawah", Vector) = (10, 50, 0, 0)
        _GlintAmount("Kepadatan Kilau", Range(0, 1)) = 0.5
        _MistColor("Kabut", Color) = (0.953, 0.890, 0.949, 1)
        _MistHeightPx("Tebal Kabut (px)", Float) = 5
        _MistStrength("Kekuatan Kabut", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Assets/_Project/Shaders/Hub/HubPixelCommon.hlsl"

        #include "DockWaves.hlsl"
        TEXTURE2D(_House0);
        TEXTURE2D(_House1);
        TEXTURE2D(_House2);

        CBUFFER_START(UnityPerMaterial)
            float4 _HouseRect0, _HouseRect1, _HouseRect2;
            float4 _SizePx;
            float _Foreground;
            half4 _Teal, _TealLight, _TealDeep, _MintMid, _Mint, _MintLight, _Foam, _SandThrough;
            float _WaveRows, _WaveSpeed, _WaveWobblePx, _TealZone, _BreakZone, _LaceAmount;
            float4 _LaceCellPx;
            float _FpsStep;
            float _OpenSea;
            float4 _StripPx;
            float _ShorePx, _ShoreSwingPx, _LapPeriod;
            half4 _Sand, _SandSpeck, _WetSand, _WetEdge;
            float _SurfaceWavePx, _CrestPx;
            float _Overlay;
            float4 _GlassAlpha;
            float4 _PostPx;
            float _PostHalfPx;
            float _GlintU;
            half4 _GlintColor;
            float4 _GlintWidthPx;
            float _GlintAmount;
            half4 _MistColor;
            float _MistHeightPx, _MistStrength;
        CBUFFER_END

        float2 Hash22(float2 p)
        {
            float3 a = frac(float3(p.xyx) * float3(123.34, 234.34, 345.65));
            a += dot(a, a + 34.45);
            return frac(float2(a.x * a.y, a.y * a.z));
        }

        // Jarak tepi sel Voronoi (F2 - F1), titik sel berayun pelan -> renda buih yang hidup.
        float VoronoiEdge(float2 p, float t)
        {
            float2 ip = floor(p);
            float2 fp = frac(p);
            float f1 = 8.0, f2 = 8.0;
            [unroll] for (int j = -1; j <= 1; j++)
            [unroll] for (int i = -1; i <= 1; i++)
            {
                float2 g = float2(i, j);
                float2 o = Hash22(ip + g);
                o = 0.5 + 0.42 * sin(t * 0.7 + 6.2831 * o);
                float d = length(g + o - fp);
                if (d < f1) { f2 = f1; f1 = d; }
                else if (d < f2) { f2 = d; }
            }
            return f2 - f1;
        }

        // Ombak naik ke pasir: cepat lalu melambat (ease-out), tahan sebentar, surut pelan (ease-in-out).
        float Lap(float phase)
        {
            float p = frac(phase);
            if (p < 0.3) { float k = p / 0.3; return 1.0 - pow(1.0 - k, 3.0); }
            if (p < 0.4) return 1.0;
            float k = (p - 0.4) / 0.6;
            return 1.0 - (0.5 - 0.5 * cos(k * 3.14159265));
        }

        // Warna air untuk kedalaman v (0 horizon/permukaan .. 1 tepi dangkal).
        // shallow = 1: ada pantai (pasir tembus, renda memudar di air dangkal); 0: laut lepas.
        half3 WaterColor(float2 px, float v, float t, float W, float shallow)
        {
            // liuk horizontal yang bergerak (gelombang)
            float wob = _WaveWobblePx * (sin(px.x / 17.0 + t * 0.9) * 0.6 + sin(px.x / 6.5 - t * 1.6) * 0.4);
            float n = HubValueNoise(float2(px.x / 24.0 + t * 0.15, px.y / 3.0));

            // baris ombak yang bergerak menuju pantai
            float rows = frac(v * _WaveRows - t * _WaveSpeed * _WaveRows + n * 0.35 + wob / 12.0);

            // proporsi teal: penuh di horizon, berkurang di zona ombak pecah, nol di air dangkal
            float tealAmt = 1.0 - smoothstep(_TealZone, _BreakZone, v + wob / 40.0);
            half3 col;
            float thr = tealAmt * 1.12 - 0.08 + (n - 0.5) * 0.25;
            if (rows < thr)
            {
                col = _Teal.rgb;
                // serpih teal terang yang memanjang
                float fleck = step(0.86, HubValueNoise(float2((px.x + t * 9.0) / 7.0, px.y / 1.5)));
                col = lerp(col, _TealLight.rgb, fleck);
            }
            else
            {
                // tepi ombak (1 px) mint tengah, lalu mint
                float edge = step(rows, thr + 0.06);
                col = lerp(_Mint.rgb, _MintMid.rgb, edge * step(0.05, tealAmt));
                // pasir tembus di air dangkal (bercak dither)
                float through = smoothstep(_BreakZone + 0.1, 1.0, v) * shallow;
                float patch = HubValueNoise(float2(px.x / 11.0 - t * 0.4, px.y / 2.5 + 3.0));
                col = lerp(col, _SandThrough.rgb, step(1.0 - through * 0.9, patch * 0.6 + HubBayer4(px) * 0.4));
                // mint terang di belakang buih
                col = lerp(col, _MintLight.rgb, step(0.8, n) * (1.0 - through));
            }

            // renda buih putih (tepi sel Voronoi), hanya di zona ombak pecah - dangkal
            float laceZone = smoothstep(_TealZone, _BreakZone, v) * lerp(1.0, 1.0 - smoothstep(0.82, 0.98, v), shallow);
            float2 lp = float2((px.x + t * 3.0) / _LaceCellPx.x, (px.y + t * _WaveSpeed * 60.0) / _LaceCellPx.y);
            float edgeDist = VoronoiEdge(lp, t);
            float lace = step(edgeDist, 0.07) * step(1.0 - _LaceAmount, laceZone * HubValueNoise(lp * 0.7 + 11.0) * 1.6);
            col = lerp(col, _Foam.rgb, lace);
            return col;
        }

        half3 Glint(half3 col, float2 px, float fromTop, float dc, float W)
        {
            float gx = _GlintU * W;
            float gw = max(1.0, lerp(_GlintWidthPx.x, _GlintWidthPx.y, dc));
            float gm = saturate(1.0 - abs(px.x - gx) / gw);
            float s = HubHash21(float2(floor(px.x / 2.0), floor(fromTop)) + floor(_Time.y * 6.0) * 0.137);
            float sparkle = step(1.0 - gm * gm * _GlintAmount, s);
            // serpih putih acak di permukaan teal (seperti referensi)
            float fleck = step(0.9975, HubHash21(px + floor(_Time.y * 3.0) * 0.71));
            col = lerp(col, _Foam.rgb, fleck);
            return (sparkle > 0.5) ? _GlintColor.rgb : col;
        }

        half3 HorizonMist(half3 col, float2 px, float fromTop, float t)
        {
            float mistH = saturate(1.0 - fromTop / max(1.0, _MistHeightPx));
            float mn = HubValueNoise(float2((px.x - t * 4.0) / 34.0, px.y / 3.0));
            return lerp(col, _MistColor.rgb, HubBand(mistH * (0.5 + 0.5 * mn) * _MistStrength, 4.0, px + 3.0, 1.0));
        }

        half4 OpenSea(float2 px, float2 size, float t)
        {
            float W = size.x;
            // Laut lepas penuh ombak. Bisa dipecah jadi beberapa pita parallax: tiap pita tahu offset-nya
            // dari horizon (_StripPx.x) dan tinggi laut total (_StripPx.y), jadi pola baris ombak menyambung.
            float totalH = (_StripPx.y > 0.5) ? _StripPx.y : size.y;
            float fromTopG = size.y - px.y + _StripPx.x;
            float2 pxG = float2(px.x, totalH - fromTopG);
            float vG = saturate(fromTopG / max(1.0, totalH));
            half3 water = WaterColor(pxG, vG, t, W, 0.0);
            water = Glint(water, pxG, fromTopG, vG, W);
            water = HorizonMist(water, pxG, fromTopG, t);
            // The inverted sky sits behind all three water strips. Match its vertical compression.
            if (_HouseRect0.z <= 0) return half4(water, 1.0h);
            float row = floor(fromTopG * 0.5);
            float drift = sin(row * 0.73 + t * 1.6) + 0.5 * sin(row * 2.1 - t * 2.0);
            float2 p = float2((px.x + round(drift * (0.5 + vG))) / W, fromTopG / 0.42);
            half farMask = SAMPLE_TEXTURE2D(_House0, sampler_PointClamp, _HouseRect0.xy + p * _HouseRect0.zw).a;
            half midMask = SAMPLE_TEXTURE2D(_House1, sampler_PointClamp, _HouseRect1.xy + p * _HouseRect1.zw).a;
            half nearMask = SAMPLE_TEXTURE2D(_House2, sampler_PointClamp, _HouseRect2.xy + p * _HouseRect2.zw).a;
            half silhouette = max(nearMask * 0.62, max(midMask * 0.45, farMask * 0.27));
            half3 tint = lerp(_MistColor.rgb, _TealDeep.rgb, 0.40 + silhouette * 0.82);
            half crest = smoothstep(0.56, 0.93, water.g);
            half opacity = lerp(0.34, 0.76, vG) + crest * 0.2;
            half3 surface = lerp(water, tint, silhouette * (1.0 - crest));
            return half4(surface, lerp(opacity, 1.0, saturate(silhouette * 1.8)));

        }

        half4 BackdropSea(float2 px, float2 size, float t)
        {
            float W = size.x;
            float fromTop = size.y - px.y;

            // bibir pantai: garis bergelombang yang maju-mundur, tiap bagian sedikit beda fase
            float shoreN = HubValueNoise(float2(px.x / 23.0, 1.7));
            float phase = t / max(0.5, _LapPeriod) + px.x / W * 0.8 + shoreN * 0.35;
            float lap = Lap(phase);
            float shoreLine = _ShorePx + (shoreN - 0.5) * 3.0 + lap * _ShoreSwingPx;
            float maxReach = _ShorePx + (shoreN - 0.5) * 3.0 + _ShoreSwingPx + 1.0;

            if (fromTop >= shoreLine)
            {
                // pasir
                half3 sand = _Sand.rgb;
                float speck = step(0.985, HubHash21(floor(px / float2(2.0, 1.0))));
                sand = lerp(sand, _SandSpeck.rgb, speck);
                if (fromTop < maxReach)
                {
                    sand = _WetSand.rgb;
                    if (fromTop < shoreLine + 1.0) sand = _WetEdge.rgb;   // garis basah tepat di bawah buih
                }
                return half4(sand, 1.0h);
            }

            float v = saturate(fromTop / max(1.0, shoreLine));
            half3 col = WaterColor(px, v, t, W, 1.0);

            // bibir buih: 1-2 px putih/mint terang yang ikut maju-mundur
            float lipThick = 1.0 + step(0.5, lap) + step(0.55, shoreN);
            if (fromTop > shoreLine - lipThick) col = (fromTop > shoreLine - 1.0) ? _Foam.rgb : _MintLight.rgb;

            col = Glint(col, px, fromTop, saturate(v), W);
            col = HorizonMist(col, px, fromTop, t);   // kabut tipis menempel horizon
            return half4(col, 1.0h);
        }

        // Buih kecil yang memeluk tiang dermaga di garis air (bergoyang 1 px), rel = px dari permukaan (negatif = di atas).
        float PostFoam(float2 px, float rel, float t)
        {
            float d = 99.0;
            [unroll] for (int i = 0; i < 4; i++) d = min(d, abs(px.x - _PostPx[i]) - _PostHalfPx);
            if (d > 4.0) return 0.0;
            float bob = step(0.5, frac(t * 0.9 + px.x * 0.013));
            float reach = 2.0 + bob;                       // seberapa jauh buih melebar dari sisi tiang
            float top = (d < 0.0) ? 0.0 : -1.0 - bob;       // di sisi tiang buih naik 1-2 px, di depan tiang hanya garis
            float bottom = (d < 0.0) ? 1.0 : 2.0 - step(1.5, d);
            float on = step(d, reach) * step(top, rel) * step(rel, bottom - 0.01);
            // sedikit bolong-bolong supaya terasa berbuih, bukan garis kaku
            return on * step(0.22, HubHash21(px + floor(t * 4.0) * 0.37));
        }

        half4 ForegroundSea(float2 px, float2 size, float t)
        {
            float W = size.x;
            // permukaan bergelombang: piksel di atas garis permukaan transparan
            float surfaceTop = DockSurface(px.x, t, _SurfaceWavePx);
            float fromTop = size.y - px.y;
            float fromSurf = fromTop - surfaceTop;
            bool glass = _Overlay > 0.5;
            if (glass && PostFoam(px, fromSurf, t) > 0.5) return half4(_Foam.rgb, 1.0h);
            if (fromTop < surfaceTop) return half4(0, 0, 0, 0);

            half3 col;
            if (fromSurf < 1.0) col = _Foam.rgb;                       // garis buih paling atas
            else if (fromSurf < _CrestPx)
            {
                // puncak mint dengan renda buih
                float2 lp = float2((px.x + t * 6.0) / (_LaceCellPx.x * 0.6), (px.y) / (_LaceCellPx.y * 0.6));
                float lace = step(VoronoiEdge(lp, t * 1.4), 0.08);
                col = lerp(_Mint.rgb, _Foam.rgb, lace);
                col = (fromSurf > _CrestPx - 2.0) ? _MintMid.rgb : col;
            }
            else
            {
                float d = saturate((fromSurf - _CrestPx) / max(1.0, size.y - _CrestPx));
                col = lerp(_Teal.rgb, _TealDeep.rgb, HubBand(d, 4.0, px, 0.9));
                // goresan gelombang di dalam air
                float row = floor(fromSurf / 4.0);
                float seg = HubValueNoise(float2((px.x + (fmod(row, 2.0) * 2.0 - 1.0) * t * 7.0) / (8.0 + d * 18.0), row * 1.7));
                float onRow = step(fmod(floor(fromSurf), 4.0), 0.5);
                col = lerp(col, _TealLight.rgb, onRow * step(0.72, seg));
            }
            col = Glint(col, px, fromSurf, saturate(fromSurf / size.y), W);

            // Lapisan kaca: air yang sama digambar di depan tiang dengan alpha bertingkat — dekat permukaan bening,
            // makin dalam makin pekat, jadi tiang terlihat tembus air lalu tenggelam ke teal dalam.
            // Garis buih atas tetap pekat supaya tiang tampak "menembus" permukaan.
            half a = 1.0h;
            if (glass && fromSurf >= 1.0)
            {
                float depth = saturate((fromSurf - 1.0) / max(1.0, size.y - surfaceTop - 1.0));
                a = (half)lerp(_GlassAlpha.x, _GlassAlpha.y, HubBand(depth, 5.0, px, 0.8));
            }
            return half4(col, a);
        }

        half4 SeaFragment(HubVaryings input) : SV_Target
        {
            float2 size = max(_SizePx.xy, float2(1, 1));
            float2 px = floor(input.uv * size) + 0.5;
            float t = HubSteppedTime(max(1.0, _FpsStep));
            half4 c;
            if (_Foreground > 0.5) c = ForegroundSea(px, size, t);
            else if (_OpenSea > 0.5) c = OpenSea(px, size, t);
            else c = BackdropSea(px, size, t);
            c.a *= input.color.a;
            return c;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex HubVertex
            #pragma fragment SeaFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex HubVertex
            #pragma fragment SeaFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
