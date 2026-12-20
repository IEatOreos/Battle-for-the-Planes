Shader "Planes/RakdosGorge" {
 Properties { _MainTex ("Rakdos Gorge",2D)="black" {} }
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
   float flicker(float a,float seed){
     return .47*sin(9.*a+seed)+.28*sin(17.*a+seed*2.4)+.17*sin(27.*a+seed*3.7)+.08*sin(43.*a-seed);
   }
   // Cinders drift through a local updraft, with staggered lifetimes.
   float3 sparks(float2 d,float t,float seed,float span){
     float3 sum=0.;
     if(abs(d.x)>span+90. || d.y>22. || d.y< -249.)return sum;
     [unroll]for(int i=0;i<8;i++){
       float id=seed+i;
       float k=rand1(id*27.6);
       float life=frac(t*(3.+fmod(i,3.))+rand1(id*87.8));
       float2 center=float2((rand1(id*12.4)-.5)*span*2.,14.*k);
       center.x+=life*(32.*sin(life*6.+id)+37.*(k-.5));
       center.y-=(106.+133.*k)*life;
       float2 v=d-center;
       float envelope=saturate(life*10.)*saturate((1.-life)*3.);
       float bright=envelope*(.75+.25*sin(28.*life+id));
       float2 size=float2(.48+.46*k,.68+1.12*k);
       sum+=bright*(float3(1.,.55,.115)*soft(v,size)+float3(.28,.048,.006)*soft(v,size*3.6));
     }
     return sum;
   }
   // Two scales of billowing ash. All temporal phases repeat every 12 seconds.
   float ash(float2 p,float a){
     float f=sin(.026*p.x+sin(.036*p.y+3.*a)+a);
     float g=cos(.035*p.y+2.*a+sin(.027*p.x+2.*a)+.55*f);
     return .44*g+.29*f+.18*sin(.086*p.x+.065*p.y+6.*a+1.36*g)+.09*sin(.153*p.y+9.*a+f+g);
   }
   float3 cascade(float3 c,float2 p,float a){
     // The molten sheet accelerates down the cliff. Use the warm core as a matte
     // to keep all movement behind the two dark foreground spires.
     float y=p.y;
     float x=p.x-211.-.13*(y-100.);
     float core=smoothstep(.58,.88,c.r)*smoothstep(.19,.48,c.r-c.b);
     float mask=core*smoothstep(65.,115.,y)*(1.-smoothstep(210.,269.,y))*(1.-smoothstep(12.,27.,abs(x)));
     float phase=3.7*sqrt(max(1.,y-58.))-16.*a;
     float grain=sin(x*1.04+.64*sin(x*.54+phase*.5))+.6*cos(x*2.3+phase*.75);
     float wave=sin(phase+.9*grain+.22*x)+.58*sin(1.75*phase-.35*x+grain);
     float glow=.13*wave+.052*grain+.14*pow(saturate(.5+.5*sin(phase+grain*1.3)),6.);
     return c+mask*float3(.46,1.,.25)*glow;
   }
   // Two parallel cuts in perspective. Advect the molten crust in overlapping
   // phases so the surface can travel continuously without moving the banks.
   float3 lavaLane(float3 c,float2 p,float t){
     float side=p.x<835.5?-1.:1.;
     float slope=side<0.?-.217:.214;
     float offset=p.x-((side<0.?515.:1162.)+slope*p.y);
     float width=8.6+.0098*p.y;
     if(abs(offset)>width+18.)return c;
     float n=offset/width;
     float a=6.283185307*t;
     float pulse=sin(.062*p.y-4.*a+side*1.37+.58*sin(.123*p.y-8.*a+n*1.6));
     float mask=(1.-smoothstep(.59,1.07,abs(n)))*smoothstep(.16,.57,c.r-c.b);
     float f=frac(8.*t+.17*side+.066*sin(n*2.1)+.03*sin(.053*p.y));
     float g=frac(f+.5);
     float2 ds=float2(slope,1.)*(32.+6.*cos(n*2.1))*smoothstep(0.,24.,min(p.y,941.-p.y));
     float2 u=(p-ds*(f-.5))/float2(1671.,941.);
     float2 v=(p-ds*(g-.5))/float2(1671.,941.);
     float3 a1=tex2Dlod(_MainTex,float4(u.x,1.-u.y,0.,0.)).rgb;
     float3 a2=tex2Dlod(_MainTex,float4(v.x,1.-v.y,0.,0.)).rgb;
     float3 lava=lerp(a2,a1,.5-.5*cos(f*6.283185307));
     float glow=exp2(-.86*n*n)*(1.-smoothstep(width+10.,width+18.,abs(offset)));
     return max(0.,lerp(c,lava,.90*mask)+pulse*(float3(.038,.018,.003)*glow+float3(.038,.085,.012)*mask));
   }
   float4 frag(v2f i):SV_Target{
     float2 p=i.uv*float2(1671.,941.);
     float3 c=backArt(i.uv);
     if(p.x>284. && p.x<1375.)return float4(lavaLane(c,p,frac(_Clock/12.)),1.);
     float t=frac(_Clock/12.),a=t*6.283185307;
     float hot=smoothstep(.24,.72,c.r-c.b);
     float billow=ash(p,a);
     if(p.x<285.){
       if(p.y<278.) {
         c=cascade(c,p,a);
         float pool=soft(p-float2(163.,37.),float2(65.,53.));
         float ripple=sin(.12*p.x+.075*p.y-10.*a+1.8*sin(.13*p.y-4.*a));
         c+=float3(.047,.106,.021)*pool*hot*ripple;
       }
       float river=(1.-smoothstep(106.,172.,p.x))*smoothstep(418.,478.,p.y);
       float heat=.6*sin(.047*p.y-5.*a+1.4*billow)+.4*sin(.063*p.x+.04*p.y-8.*a);
       c+=float3(.16,.088,.021)*river*hot*heat;
       float bank=soft(p-float2(27.,298.),float2(61.,164.))+soft(p-float2(37.,708.),float2(86.,125.));
       float mist=soft(p-float2(195.,266.),float2(43.,28.));
       c+=float3(.105,.053,.040)*bank*(billow+.22)+mist*(.45+.55*billow)*float3(.14,.05,.01);
       float3 embers=sparks(p-float2(65.,535.),t,3.,46.)+sparks(p-float2(70.,859.),t,14.,43.)+sparks(p-float2(210.,266.),t,26.,30.);
       c+=embers*.73*(1.-smoothstep(112.,164.,p.x)*smoothstep(262.,427.,p.y))*(1.-smoothstep(244.,280.,p.x));
     }else{
       float haze=soft(p-float2(1512.,247.),float2(70.,225.))+soft(p-float2(1559.,528.),float2(73.,178.))+soft(p-float2(1605.,875.),float2(93.,125.));
       float edge=smoothstep(1405.,1495.,p.x-.095*p.y);
       float fog=ash(float2(p.x*.73,p.y*.81),a);
       c+=float3(.104,.036,.034)*edge*haze*(fog+.24);
       float lit=soft(p-float2(1604.,135.),float2(13.,27.))*flicker(a,3.)+
          soft(p-float2(1626.,269.),float2(16.,32.))*flicker(a,7.)+
          soft(p-float2(1627.,532.),float2(25.,39.))*flicker(a,9.)+
          soft(p-float2(1612.,810.),float2(23.,39.))*flicker(a,13.);
       c+=float3(.26,.132,.023)*lit*hot;
       c+=.41*edge*(sparks(p-float2(1542.,401.),t,41.,68.)+sparks(p-float2(1592.,895.),t,50.,53.));
     }
     return float4(max(c,0.),1.);
   }
   ENDCG
  }
 }
}

