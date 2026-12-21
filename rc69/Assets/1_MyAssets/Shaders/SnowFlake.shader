// Bông tuyết cho ParticleSystem (Built-in RP). Không cần texture: vẽ chấm tròn mềm theo UV.
Shader "Raccoon/SnowFlake"
{
    Properties
    {
        _Softness ("Độ mềm viền", Range(0.05, 1)) = 0.6
        _Brightness ("Độ sáng", Range(0.5, 2)) = 1.1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            half _Softness;
            half _Brightness;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; UNITY_FOG_COORDS(1) };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2 - 1;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                half d = length(i.uv);
                half a = 1 - smoothstep(1 - _Softness, 1, d);
                fixed4 c = fixed4(i.color.rgb * _Brightness, i.color.a * a);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
