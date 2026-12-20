Shader "Planes/CanopyVista" {
 Properties {
    _MainTex ("Canopy platform", 2D) = "black" {}

 }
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
   float hash21(float2 p){
     float3 h=frac(p.xyx*float3(.1031,.1030,.0973));
     h+=dot(h,h.yzx+33.33);
     return frac((h.x+h.y)*h.z);
   }
   float field(float2 p){
     float2 a=floor(p),b=frac(p);b=b*b*(3.-2.*b);
     return lerp(lerp(hash21(a),hash21(a+float2(1,0)),b.x),lerp(hash21(a+float2(0,1)),hash21(a+1.),b.x),b.y);
   }
   float spot(float2 p,float2 c,float2 size){
     float2 d=(p-c)/size;
     return saturate(1.-dot(d,d));
   }
   float3 drift(float2 uv,float cycle,float scale,float salt){
     float2 q=uv*float2(18,10)*scale;
     q.y+=cycle*3.+salt*.38;
     q.x+=.28*sin(6.283185*cycle+uv.y*7.+salt);
     float2 cell=floor(q);
     float n=hash21(cell+salt-float2(0,3*floor(cell.y/3)));
     float2 f=frac(q)-.5+.27*float2(sin(31*n+6.283185*cycle),cos(53*n));
     float r=length(f);
     float pulse=.5+.5*sin(cycle*12.56637+48*n);
     return float3(1.,.78,.28)*(.2+.8*pulse)*smoothstep(.47,.86,n)*(.75*exp2(-r*r*2000.)+.13*exp2(-r*r*95.));
   }
   // A few tumbling leaves follow distinct paths on the outer ledges.
   float3 leaves(float3 c,float2 uv,float cycle){
     [unroll] for(int k=0;k<6;k++){
       float phase=frac(cycle+k*.377);
       float turn=phase*6.2831853;
       float2 center=float2(.078+.045*sin(2.*turn+k)+.035*cos(turn*3.+k*13.),phase*1.24-.12);
       if(k%2==1)center.x=1.-center.x;
       float2 d=(uv-center)*float2(1.77778,1.);
       float sn,cs;sincos(1.5*sin(3.*turn+k)+turn,sn,cs);
       float2 q=float2(dot(d,float2(cs,sn)),dot(d,float2(-sn,cs)));
       q/=float2(.010+k*.0006,.001+.004*abs(cos(turn*4.+k)));
       float b=1.-smoothstep(.75,1.08,q.x*q.x+abs(q.y));
       float3 col=lerp(float3(.18,.29,.023),float3(.97,.79,.17),.5+.5*sin(4.*turn+k));
       c=lerp(c,col*(q.y>0.?1.:.67),b*.92);
     }
     return c;
   }
   // Two offset fields of pollen in screen space. Each mote fades before wrapping.
   float sunlightMotes(float2 uv,float a,float seed,float density){
     float2 grid=float2(12.,7.)*density;
     float2 q=uv*grid+seed;
     float2 cell=floor(q);
     float n=hash21(cell+seed), b=hash21(cell.yx+seed*7.);
     float t=frac(a/6.2831853+b);
     float fade=smoothstep(0.,.22,t)*(1.-smoothstep(.73,1.,t));
     float2 center=float2(.23+.53*n+.105*sin(a+31.*b)+.16*(t-.5),.81-.62*t+.055*sin(2.*a+n*54.));
     float2 d=(frac(q)-center)/grid*float2(1280.,720.);
     float r=dot(d,d);
     float pulse=.5+.5*cos(2.*a+41.*n);
     float sparkle=pow(saturate(.5+.5*cos(a+62.*b)),22.)*smoothstep(.59,.91,n);
     float2 u=abs(float2(.97*d.x+.24*d.y,.97*d.y-.24*d.x));
     float rays=exp2(-.034*u.x*u.x-1.5*u.y*u.y)+exp2(-.09*u.y*u.y-1.7*u.x*u.x);
     float dust=(.32*exp2(-r*.75*density)+.048*exp2(-r*.048))*(.4+.6*pulse);
     return fade*smoothstep(.29,.58,n)*(dust+sparkle*(.30*rays+.12*exp2(-r*.025)));
   }
   float4 frag(v2f i):SV_Target{
     float2 p=i.uv;
     float cycle=frac(_Clock/12.),a=cycle*6.2831853;
     float2 wind=float2(cos(a),sin(a));
     float edge=smoothstep(.28,.465,abs(p.x-.5));
     float3 c=backArt(p);
     // The lip of the falls bends toward the left as the two streams merge.
     float h=saturate((p.y-.562)/.205);
     float x=p.x-.059+.011*h;
     float mask=(1.-smoothstep(.013,.026,abs(x)))*smoothstep(.546,.598,p.y)*(1.-smoothstep(.727,.795,p.y));
     float aqua=smoothstep(.01,.14,c.g-c.r)*smoothstep(.2,.56,c.b);
     float2 flow=float2(x*292.,p.y*27.-cycle*72.);
     float v=field(float2(flow.x,12.+10.*sin(flow.y*.26179939)));
     float jet=sin(6.283185*(flow.y*.25+field(float2(x*442.,3.))*3.));
     float foam=spot(p,float2(.043,.77),float2(.055,.071));
     float spray=field(p*float2(90.,55.)+wind*2.);
     c+=float3(.64,.89,1.)*(mask*(.25+.75*aqua)*(.19*jet+.15*(v-.5))+.32*foam*spray);
     float creek=spot(p,float2(.025,.508),float2(.067,.070))*aqua;
     c+=float3(.51,.87,1.)*creek*(.06+.1*sin(p.x*221.+p.y*136.-a*13.+spray*4.));
     // Soft moving shade and sunlight along the forest rim.
     float mottled=field(p*float2(32,18)+wind*.87);
     float light=field(p*float2(8,5)+wind*.57);
     c*=1.+(.055+.43*edge)*(light*.65+mottled*.65-.65);
     float shaft=pow(saturate(.5+.5*sin((p.x+.31*p.y)*57.+.9*sin(a)+2.*light)),5.);
     c+=float3(1.,.86,.47)*shaft*edge*.065*(1.-p.y);
     float glint=spot(p,float2(0.897,0.355),float2(0.024,0.048))*pow(saturate(c.r),4.)*(.5+.5*sin(a*2.));
     c+=float3(1.,.78,.31)*glint*.34;
     if(edge>.001)c+=edge*(drift(p,cycle,1.,7.)+drift(p,cycle,1.74,35.));
     float motes=sunlightMotes(p,a,3.23,1.)+.64*sunlightMotes(p,a,9.76,.78);
     c+=float3(1.,.85,.44)*motes*(1.-.86*edge);
     if(edge>.001)c=leaves(c,p,cycle); return float4(max(c,0.),1);
   }
   ENDCG
  }
 }
}




