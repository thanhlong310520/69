// Lớp tuyết mỏng phủ lên sàn (Built-in RP). Độ phủ lấy từ alpha của vertex color (bake sẵn bởi SnowEffectTool),
// thêm noise theo toạ độ thế giới để tuyết loang lổ tự nhiên và lấp lánh nhẹ khi camera di chuyển.
Shader "Raccoon/SnowGround"
{
    Properties
    {
        _Color ("Màu tuyết", Color) = (0.96, 0.98, 1, 1)
        _ShadeColor ("Màu chỗ tối", Color) = (0.78, 0.86, 0.96, 1)
        _Opacity ("Độ đậm", Range(0, 1)) = 0.85
        _NoiseScale ("Cỡ vân tuyết", Float) = 0.45
        _SparkleDensity ("Mật độ lấp lánh", Float) = 5
        _Sparkle ("Độ lấp lánh", Range(0, 3)) = 1.2
    }
    SubShader
    {
        Tags { "Queue"="Transparent-50" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Offset -1, -1

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert alpha:fade noforwardadd nolightmap nodynlightmap nodirlightmap nometa
        #pragma target 3.0

        fixed4 _Color, _ShadeColor;
        half _Opacity, _NoiseScale, _SparkleDensity, _Sparkle;

        struct Input { float4 color : COLOR; float3 worldPos; float3 viewDir; };

        float hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float vnoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            float2 u = f * f * (3 - 2 * f);
            return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), u.x),
                        lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), u.x), u.y);
        }

        // mesh không lưu normal (giảm dung lượng build): sàn phẳng nên normal luôn hướng lên
        void vert (inout appdata_full v) { v.normal = float3(0, 1, 0); }

        void surf (Input IN, inout SurfaceOutput o)
        {
            float2 p = IN.worldPos.xz;
            float n = vnoise(p * _NoiseScale) * 0.65 + vnoise(p * _NoiseScale * 3.1 + 17.3) * 0.35;

            o.Albedo = lerp(_ShadeColor.rgb, _Color.rgb, saturate(n * 1.4));
            o.Alpha = saturate(IN.color.a * _Opacity * (0.7 + 0.45 * n));

            // lấp lánh: chấm nhỏ ngẫu nhiên, đổi theo hướng nhìn nên nhấp nháy khi camera chạy
            float2 sp = p * _SparkleDensity;
            float2 cell = floor(sp);
            float2 viewKey = floor(normalize(IN.viewDir).xz * 6);
            float h = hash21(cell + viewKey * 13.7);
            float dotMask = 1 - smoothstep(0.05, 0.14, length(frac(sp) - 0.5));
            o.Emission = step(0.965, h) * dotMask * _Sparkle * IN.color.a;
        }
        ENDCG
    }
    FallBack Off
}
