// Battle for the Planes - the foil of the pack opening's 3D pouch (PackPouch3D.cs). Two sides in one pass, told
// apart by the normal: the mesh's normals point out of the printed side (front sheet, _Mode 0) or the outside
// (back sheet, _Mode 1). The print keeps its own photographed lighting, so it only gets a faint moving sheen;
// the warm glint runs along the upper crimp (V above 0.91). The plain dark foil covers the back and edges, and
// the inside of both sheets is silver. _Backlight warms the edges when light comes from behind the pack.
// _Sheen sweeps a reflection band across the foil; it follows the surface's normals, so it slides and bends as
// the pack turns and bulges. _Seam lights the line under the top seal before it splits. A back print
// (_BackTex), a foil inside (_InsideTex) and a crinkle map (_CrinkleTex) are used when the artist's files exist.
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
        _Seam ("Seam light", Float) = 0
        _SheenPos ("Sheen position (U)", Float) = -1
        _Sheen ("Sheen strength", Float) = 0
        _BackTex ("Back print", 2D) = "black" {}
        _HasBack ("Has back print", Float) = 0
        _InsideTex ("Inside of the foil", 2D) = "white" {}
        _HasInside ("Has inside", Float) = 0
        _CrinkleTex ("Crinkle (grey)", 2D) = "gray" {}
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

            sampler2D _MainTex, _BackTex, _InsideTex, _CrinkleTex;
            float4 _Tint;
            float _Mode, _GlintPos, _Glint, _Backlight, _Seam, _SheenPos, _Sheen, _HasBack, _HasInside;

            float sq(float x) { return x * x; }       // pow(x, 2) is undefined for a negative x on some GPUs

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
                // crinkles: a small tilt of the normal from the grey map (flat grey = none)
                float c0 = tex2D(_CrinkleTex, i.uv * 3).r, cx = tex2D(_CrinkleTex, i.uv * 3 + float2(0.004, 0)).r, cy = tex2D(_CrinkleTex, i.uv * 3 + float2(0, 0.004)).r;
                float3 n = normalize(i.wn + float3(c0 - cx, c0 - cy, 0) * 6);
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
                    float3 silver = _HasInside > 0.5 ? tex2D(_InsideTex, i.uv).rgb : float3(0.70, 0.72, 0.76);
                    col = silver * (0.55 + 0.45 * diff) + spec * 0.9 + rim * 0.25;                       // silver inside
                }
                else if (_Mode < 0.5)
                {
                    col = tex.rgb * _Tint.rgb * (0.9 + 0.12 * diff) + spec * 0.10;                     // the print
                    float g = exp(-sq((i.uv.x - _GlintPos) / 0.07)) * smoothstep(0.885, 0.915, i.uv.y);
                    col += g * _Glint * float3(1.0, 0.78, 0.42) * 1.5;
                    // the seam: a hot line under the top seal, brightest in the middle where it will split
                    float seam = exp(-sq((i.uv.y - 0.905) / 0.006)) * (0.45 + 0.55 * exp(-sq((i.uv.x - 0.5) / 0.18)));
                    seam += exp(-sq((i.uv.x - 0.5) / 0.01)) * smoothstep(0.84, 0.905, i.uv.y) * 0.6;
                    col += seam * _Seam * float3(1.0, 0.86, 0.55) * 2.2;
                }
                else
                {
                    float3 back = _HasBack > 0.5 ? tex2D(_BackTex, float2(1 - i.uv.x, i.uv.y)).rgb : float3(0.055, 0.06, 0.075);
                    col = back * (0.6 + 0.6 * diff) + spec * 0.35 + rim * 0.12;                        // dark foil or the back print
                }
                // the reflection band: where the reflected view points along the moving band, the foil flashes
                float3 r = reflect(-v, nf);
                float band = exp(-sq((r.x * 0.9 + r.y * 0.35 + (i.uv.x - _SheenPos) * 1.4) / 0.12));
                col += band * _Sheen * (side >= 0 ? 0.32 : 0.5) * float3(1.0, 0.97, 0.92);
                col += _Backlight * rim * float3(1.0, 0.75, 0.38) * 1.6;
                return float4(col, 1);
            }
        ENDCG
        }
    }
    Fallback Off
}
