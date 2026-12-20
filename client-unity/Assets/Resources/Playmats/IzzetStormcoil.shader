Shader "Planes/IzzetStormcoil" {
 Properties { _MainTex ("Stormcoil",2D)="black" {} }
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
       o.uv = float2(uv.x,1.-uv.y);
       return o;
   }
   float3 backArt(float2 p){return tex2D(_MainTex,float2(p.x,1.-p.y)).rgb;}
   float bloom(float2 p,float2 s){p/=s;return exp2(-dot(p,p)*1.44);}
   float rnd(float i){return frac(52.9829189*frac(i*0.06711056));}
   float wire(float2 p,float2 a,float2 b,float t,float seed){
     float2 d=b-a; p-=a; float u=saturate(dot(d,p)/dot(d,d));
     float2 normal=normalize(float2(d.y,-d.x));
     float k=u*14; float f=floor(k);
     float r=lerp(rnd(f*37.7+seed),rnd((f+1.)*37.7+seed),frac(k));
     float disp=(sin(10.*u+seed+t)*8.+4.*sin(23.*u+seed-t)+17.*(r-.5))*sin(3.14159265*u);
     float2 q=p-d*u-normal*disp;
     float v=dot(q,q);
     return 1.25*exp2(-v*.75)+.26*exp2(-v*.035);
   }
   float lamp(float2 p,float a,float f){
     float k=pow(saturate(.5+.5*cos(7.*a-f)),6.);
     return (bloom(p,6.)+.38*bloom(p,18.))*k;
   }
   float4 frag(v2f i):SV_Target{
     float2 p=i.uv*float2(1672.,941.);
     float u=frac(_Clock/12.),a=u*6.283185307;
     float3 c=backArt(i.uv);
     if(p.x>466. && p.x<1200.)return float4(c,1.);
     if(p.x<466.){
       float power=.53+.20*sin(6.*a)+.13*sin(21.*a)+.08*sin(47.*a);
       float2 q=p-float2(124.,247.);
       float heat=bloom(q,float2(99.,108.));
       float cold=smoothstep(.12,.55,c.b-c.r);
       c*=1.+cold*(power-.5)*.59;
       c+=float3(.028,.40,.74)*heat*power;
       c+=float3(.015,.12,.33)*bloom(p-float2(189,324),float2(135,218))*power;
       float lamps=lamp(p-float2(104,338),a,0.)+lamp(p-float2(159,329),a,1.3)
           +lamp(p-float2(201,302),a,2.6)+lamp(p-float2(222,265),a,3.9);
       c+=float3(.26,.73,1.)*lamps;
       if(p.y<344. && p.x<350.){
         float seed=floor(u*108.)*57.22;
         float h=wire(p,float2(294,29),float2(313,118),a*14.,seed+43.)+
            wire(p,float2(313,118),float2(255,211),a*10.,seed);
         float spark=pow(saturate(.5+.5*sin(5.*a+.8*sin(3.*a))),6.);
         float inner=wire(p,float2(125,289),float2(136,180),a*17.,seed+17.);
         c+=float3(.48,.81,1.)*(h*spark+inner*power);
       }
     }else{
       float2 v=p-float2(1662.,740.);
       float rr=length(v);
       float hot=.5+.28*sin(a*5.)+.13*sin(11.*a)+.08*sin(a*29.);
       float intensity=bloom(v,float2(236,255));
       c+=float3(.19,.047,.007)*intensity*hot;
       if(rr<162.){
         float2 n=v/max(1.,rr);
         float z=a*6.+rr*.062;
         float rot=dot(n,float2(cos(z),sin(z)));
         float s=pow(saturate(1.-abs(rot)),3.);
         float mask=smoothstep(.34,.95,c.r)*smoothstep(.1,.47,c.r-c.b)*(1.-smoothstep(98.,157.,rr));
         c+=mask*(float3(.32,.32,.045)*s+float3(.16,.105,.003)*sin(rr*.19-a*9.+rot*4.));
       }
       float eye=pow(saturate(.5+.5*cos(a*3.)),6.);
       c+=float3(1.,.45,.06)*eye*(bloom(p-float2(1405,360),4.)+.35*bloom(p-float2(1405,360),13.));
       float2 glass=p-float2(1610,100);
       c+=float3(.03,.39,.6)*bloom(glass,float2(26,33))*(.5+.48*sin(7.*a));
       if(abs(glass.x)<25. && abs(glass.y)<42.){
         [unroll]for(int j=0;j<6;j++){
           float m=frac(u*(4.+fmod(j,3.))+rnd(j+2.));
           float2 b=glass-float2((rnd(j*3.+6.)-.5)*36.+2.*sin(a*4.+j),21.-61.*m);
           c+=float3(.45,.79,.95)*bloom(b,1.6)*sin(m*3.14159);
         }
       }
       if(p.y>280. && p.x>1220.){
         [unroll]for(int l=0;l<14;l++){
           float life=frac(u*(2.+fmod(l,4.))+rnd(l*2.75));
           float h=rnd(l*6.3+7.);
           float2 start=float2(1490.+170.*sin(l*12.1),675.+h*173.);
           float2 delta=p-start-float2(23.*sin(l+a*4.)-life*(37.+77.*h),-life*(150.+215.*h));
           float fade=sin(3.14159*life)*(.78+.2*sin(a*15.+l));
           c+=float3(1.,.36,.045)*fade*(1.8*bloom(delta,float2(1.55,3.3))+.3*bloom(delta,8.));
         }
       }
     }
     return float4(max(c,0.),1.);
   }
   ENDCG
  }
 }
}
