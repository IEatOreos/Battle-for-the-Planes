Shader "Planes/Orrery Pearl Glass"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            Cull Back
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float3 norm:TEXCOORD0; float3 view:TEXCOORD1; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.norm = UnityObjectToWorldNormal(v.normal);
                o.view = WorldSpaceViewDir(v.vertex);
                return o;
            }
            half4 frag(v2f i):SV_Target
            {
                half3 n = normalize(i.norm);
                half3 v = normalize(i.view);
                half facing = saturate(dot(v,n));
                half rim = pow(1-facing,3);
                half3 ref = reflect(-v,n);
                half sun = saturate(dot(ref,normalize(float3(-1,.83,.63))));
                half gloss = pow(sun,190) + .28*pow(sun,17);
                half sea = pow(saturate(dot(ref,normalize(float3(.2,-.7,-.63)))),8);
                half3 c = rim*half3(.48,.88,.81) + gloss*half3(1,.94,.77) + sea*half3(.09,.39,.44);
                return half4(c, .035+.6*rim);
            }
            ENDCG
        }
    }
}
