Shader "Planes/BlindEternities" {
 Properties { _MainTex ("The Blind Eternities", 2D) = "black" {} }
 SubShader {
  Tags { "Queue"="Background" "RenderType"="Opaque" }
  Pass {
   Cull Off ZWrite Off ZTest Always
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 3.5
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   float _Clock;
   struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
   v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0) {
       v2f o;
       o.pos = float4(uv * 2 - 1, UNITY_NEAR_CLIP_VALUE, 1);
       o.pos.y *= _ProjectionParams.x;
       o.uv = uv;
       return o;
   }
   float3 plate(float2 uv) { return tex2D(_MainTex, uv).rgb; }
   #include "AetherLight.cginc"
   float4 frag(v2f i) : SV_Target { return float4(aether(i.uv, _Clock), 1); }
   ENDCG
  }
 }
}
