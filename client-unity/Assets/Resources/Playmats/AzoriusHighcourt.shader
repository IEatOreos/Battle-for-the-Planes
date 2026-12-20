Shader "Planes/AzoriusHighcourt" {
 Properties { _MainTex ("Court of the High Spires",2D)="black" {} }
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
   float soft(float2 p,float2 r){p/=r;return exp2(-dot(p,p)*1.44);}
   float rand1(float n){return frac(52.9829189*frac(n*.06711056));}
   float starRay(float2 p,float a){
       float b=pow(saturate(.5+.5*cos(a)),22.);
       float2 q=float2(p.x*.91+p.y*.41,p.y*.91-p.x*.41);
       return b*(soft(q,10.)*.28+soft(q,float2(14.,.8))*.6+soft(q,float2(.8,10.))*.45);
   }
   // Arc length and lateral position along the recessed channel, in painting pixels.
   float2 reach(float2 p,float2 a,float2 b,float start){
     float2 v=b-a;
     float len=length(v);
     float k=saturate(dot(p-a,v)/(len*len));
     return float2(start+len*k,dot(p-a,float2(v.y,-v.x))/len);
   }
   float2 lineUV(float2 p){
     float2 uv=float2(0.,99.);
     float nearest=1.e7;
     float2 prev=float2(691.,608.);
     float dist=973.;
     #define NEXT(X,Y) {float2 pt=float2(X,Y);float2 z=reach(p,prev,pt,dist);float2 v=pt-prev;float ll=length(v);float2 e=p-prev-v*((z.x-dist)/ll);float l=dot(e,e);if(l<nearest){nearest=l;uv=z;}dist+=ll;prev=pt;}
     NEXT(626,620) NEXT(546,631) NEXT(468,636)
     NEXT(400,638) NEXT(356,644) NEXT(314,657) NEXT(274,672)
     NEXT(237,678) NEXT(192,679) NEXT(146,673) NEXT(108,664) NEXT(83,650)
     #undef NEXT
     return uv;
   }
   float3 current(float3 c,float2 uv,float a,float weight){
     // Multiple travel bands with integer phase counts make a 12 s loop.
     float s=uv.x,n=uv.y;
     float u=s*.065-a*13.;
     float phase=s*.103-a*21.+.54*sin(n*.34+sin(u));
     float crossWake=sin(n*.87+.98*sin(u+sin(n*.44))+.62*sin(s*.035-a*7.));
     float glints=pow(saturate(.5+.5*crossWake),6.)*pow(saturate(.5+.5*cos(phase)),2.);
     float ripples=sin(phase+crossWake)*.048+cos(u-.08*n)*.035;
     return c+weight*(float3(.58,.97,1.)*ripples+float3(.65,.96,1.)*.32*glints);
   }
   // The two arcs share a source and a drain. Angle increases clockwise in painting space.
   float3 runnel(float3 c,float2 p,float a){
     if(p.y<202. || p.y>697. || p.x<84. || p.x>1347.)return c;
     float2 q=p-float2(830.5,435.);
     float radius=length(q);
     if(radius<194.) return c;
     float wet=smoothstep(.025,.165,c.b-c.r)*smoothstep(.014,.125,c.g-c.r);
     if(wet<.001) return c;
     float3 outColor=c;
     if(abs(radius-215.)<25.){
       float theta=atan2(q.y,q.x)+.300;
       float cw=theta<0.?theta+6.283185307:theta;
       float arc=cw<2.59?cw:6.283185307-cw;
       float lateral=radius-215.;
       float mask=(1.-smoothstep(7.,15.,abs(lateral)));
       float mixAtOutlet=smoothstep(0.,.15,abs(cw-2.59));
       float mixAtInlet=smoothstep(0.,.12,arc);
       outColor=current(c,float2(305.+215.*arc,lateral),a,
            wet*mask*mixAtOutlet*mixAtInlet);
     }
     if(p.x>1032. && abs(p.y-373.)<17.){
       float2 uv=float2(1340.-p.x,p.y-373.);
       float mask=(1.-smoothstep(7.,13.,abs(uv.y)))*smoothstep(1032.,1054.,p.x);
       outColor=current(outColor,uv,a,wet*mask*(1.-smoothstep(1315.,1343.,p.x)));
     }
     if(p.y>590. && p.x<695.){
       float2 uv=lineUV(p);
       float mask=(1.-smoothstep(7.,14.,abs(uv.y)))*smoothstep(85.,145.,p.x);
       outColor=current(outColor,uv,a,wet*mask*(1.-smoothstep(668.,695.,p.x)));
     }
     return outColor;
   }
   float4 frag(v2f i):SV_Target{
     float2 p=i.uv*float2(1671.,941.);
     float t=frac(_Clock/12.),a=t*6.283185307;
     float3 c=backArt(i.uv);
     c=runnel(c,p,a);
     if(p.x>475. && p.x<1190.)return float4(max(c,0.),1.);
     bool leftSide=p.x<500.;
     // Elevated channel passes behind the new upper rotunda.
     if(p.x>1432. && p.y<175.){
       float n=p.y-147.+(p.x-1440.)*.48;
       float wet=smoothstep(.014,.125,c.g-c.r)*smoothstep(.02,.16,c.b-c.r);
       float mask=(1.-smoothstep(13.,26.,abs(n)))*smoothstep(1440.,1464.,p.x);
       mask*=smoothstep(0.,7.,(p.x-1440.)*.72+155.-p.y);
       c=current(c,float2((1440.-p.x)*1.11,n),a,wet*mask);
     }
     float3 gold=float3(1.,.865,.54);
     if(leftSide){
       c+=gold*(starRay(p-float2(110,87),a*2.+1.)+starRay(p-float2(124,232),a+3.5)+starRay(p-float2(174,546),a*3.));
     }else{
       c+=gold*(starRay(p-float2(1544,642),a*2.+4.)+starRay(p-float2(1409,108),a+1.)+starRay(p-float2(1627,80),a*3.+2.));
       if(p.x>1220. && p.y>180. && p.y<920.){
         [unroll]for(int n=0;n<9;n++){
           float life=frac(t*(1.+fmod(n,2.))+rand1(n*18.2));
           float r=rand1(n*62.+2.);
           float2 pos=float2(1490.+83.*r-185.*life+24.*sin(life*11.+n),277.+(n<4?342.:0.)+life*(215.+r*125.));
           float2 v=p-pos;
           float u=life*16.+n*3.;
           float2 l=float2(v.x*cos(u)+v.y*sin(u),v.y*cos(u)-v.x*sin(u));
           float amount=sin(3.14159265*life);
           float leaf=soft(l,float2(4.6,1.+1.4*abs(sin(u*1.65))))*amount;
           c*=1.-soft(v-float2(-8.,11.),5.)*amount*.11;
           c=lerp(c,lerp(float3(.43,.20,.05),gold,.55+.45*sin(u)),leaf*.93);
         }
       }
     }
     float sun=soft(p-(leftSide?float2(318,87):float2(1334,106)),float2(113,165));
     c+=gold*sun*(.027*sin(a*2.+p.x*.012)+.013*cos(a*3.+p.y*.045));
     return float4(max(c,0.),1.);
   }
   ENDCG
  }
 }
}


