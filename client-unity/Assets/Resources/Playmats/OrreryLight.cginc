// All spatial effects use the artwork's 16:9 coordinate system.
float halo(float2 d, float size) {return size*size/(dot(d,d)+size*size);}
float3 orrery(float2 uv, float t, float tide) {
    float2 scale=float2(1.77778,1);
    float2 p=(uv-float2(.5,.543))*scale;
    float2 orb=(uv-float2(.054,.553))*scale;
    float2 eye=(uv-float2(.876,.885))*scale;
    float r=length(p);
    float3 stone=plate(uv);
    float sea=smoothstep(.10,.29,stone.g-stone.r)*smoothstep(.54,.74,abs(p.x));
    float night=tide*tide*(3-2*tide);
    float3 c=stone*lerp(float3(1.04,1,.96),float3(.33,.49,.69),night);
    float wave=sin(p.x*86+t*1.5+sin(p.y*59+t))+sin(p.y*74-t*1.1+sin(p.x*44-t));
    float caustic=pow(saturate(1-abs(wave)*.72),5);
    c+=sea*float3(.29,.76,.84)*(.09+caustic*.42+night*.21);
    // Reflected sunlight through moving gaps in the ruined dome.
    float shafts=p.x+p.y*.71+.04*sin(.24*t);
    float light=pow(saturate(.5+.5*cos(shafts*23+sin(shafts*38))),5);
    c+=float3(1,.89,.63)*light*.084*halo(p+float2(.36,-.32),.26)*(1-night);
    float3 cyan=float3(.14,.88,1), gold=float3(1,.45,.08);
    c+=cyan*(halo(orb,.048)+.22*halo(orb,.15))*(.38+.09*sin(2*t)+.62*night);
    c+=gold*(halo(eye,.017)+.21*halo(eye,.06))*(.69+.19*sin(t*1.8)+night);
    // Sweep across gold inlays, with a brighter eclipse state.
    float brass=smoothstep(.028,.18,stone.r-stone.b);
    float2 hand=float2(cos(t*.31),sin(t*.31));
    float sweep=pow(saturate(dot(p,hand)/max(.001,r)),22);
    float ringMask=1-smoothstep(.535,.6,r);
    float inlay=lerp(.22,1.,ringMask)*smoothstep(.06,.18,stone.r-stone.g+.035);
    c+=brass*gold*(night*.59+.42*sweep)*(.5+stone.r)*inlay;
    c+=gold*halo(p,.012)*(.6+night);
    // Moving star points follow the engraved orbits.
    for(int j=0;j<4;j++){
        float a=j*2.39+t*(.09+.036*j);
        float radius=j==0?.15:(j==1?.245:(j==2?.434:.515));
        float2 d=p-radius*float2(cos(a),sin(a));
        float star=halo(d,.0026)+.22*halo(d,.012)+.45*halo(d*float2(.18,2),.002);
        c+=lerp(gold,cyan,frac(j*.5)*2)*star*(.46+night);
    }
    // Ambient plankton rising at the two edges.
    float2 cell=(p-float2(.008*sin(t+p.y*14),.025*t))*float2(14,12);
    float hash=frac(sin(dot(floor(cell),float2(41.31,73.17)))*9876.12);
    float2 q=frac(cell)-(.25+.5*float2(hash,frac(hash*16)));
    c+=lerp(cyan,gold,hash)*halo(q,.018)*smoothstep(.47,.81,abs(p.x))*pow(sin(3.14159*frac(cell.y)),2)*(.6+.4*sin(hash*53+t*2));
    return saturate(c);
}

