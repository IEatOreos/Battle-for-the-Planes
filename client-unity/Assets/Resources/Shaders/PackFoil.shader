// Battle for the Planes - the foil of the pack opening's 3D pouch (PackPouch3D.cs). Two sides in one pass, told
// apart by the normal: the mesh's normals point out of the printed side (front sheet, _Mode 0) or the outside
// (back sheet, _Mode 1). The print keeps its own photographed lighting, so it only gets a faint moving sheen;
// the warm glint runs along the upper crimp (V above 0.91). The plain dark foil covers the back and edges, and
// the inside of both sheets is silver. _Backlight warms the edges when light comes from behind the pack.
Shader "Planes/Pack Foil"
{
    Properties
    {
        _MainTex ("Print", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Mode ("Sheet (0 front, 1 back)", Float) = 0
        _GlintPos ("Glint position (U)", Float) = -1
        _Glint ("Glint strength", Float) = 0
        _Backlight ("Backlight", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "IgnoreProjector"="True" }
        Cull Off
        ZWrite On
        ZTest LEqual

        Pass
        {
        CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Tint;
            float _Mode, _GlintPos, _Glint, _Backlight;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wn : TEXCOORD1;
                float3 wp : TEXCOORD2;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 tex = tex2D(_MainTex, i.uv);
                clip(tex.a - 0.5);                       // the art's own transparent edges stay open
                float3 n = normalize(i.wn);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float side = dot(n, v);                  // > 0: the printed side (or the outside) faces the eye
                float3 nf = side >= 0 ? n : -n;
                // a key light on the eye's side, upper left, that drifts slowly so the foil seems to move
                float3 L = normalize(float3(-0.35 + 0.25 * sin(_Time.y * 0.9), 0.55, -1.0));
                float3 H = normalize(L + v);
                float diff = saturate(dot(nf, L));
                float spec = pow(saturate(dot(nf, H)), 48);
                float rim = pow(1 - saturate(abs(side)), 3);
                float3 col;
                if (side < 0)
                {
                    col = float3(0.70, 0.72, 0.76) * (0.55 + 0.45 * diff) + spec * 0.9 + rim * 0.25;   // silver inside
                }
                else if (_Mode < 0.5)
                {
                    col = tex.rgb * _Tint.rgb * (0.9 + 0.12 * diff) + spec * 0.10;                     // the print
                    float g = exp(-pow((i.uv.x - _GlintPos) / 0.07, 2)) * smoothstep(0.885, 0.915, i.uv.y);
                    col += g * _Glint * float3(1.0, 0.78, 0.42) * 1.5;
                }
                else
                {
                    col = float3(0.055, 0.06, 0.075) * (0.6 + 0.6 * diff) + spec * 0.35 + rim * 0.12;  // dark foil
                }
                col += _Backlight * rim * float3(1.0, 0.75, 0.38) * 1.6;
                return float4(col, 1);
            }
        ENDCG
        }
    }
    Fallback Off
}
