// Positions are in picture heights. The two painted tears have independent clocks.
float2 aeTurn(float2 p, float angle)
{
    float s, c;
    sincos(angle, s, c);
    return float2(c*p.x - s*p.y, s*p.x + c*p.y);
}

float3 aeSeed(float2 cell)
{
    float3 h = frac(cell.xyx * float3(.1031, .1030, .0973));
    h += dot(h, h.yzx + 33.33);
    return frac((h.xxy + h.yzz) * h.zyx);
}

// Advection in a curved stream. Two depths move independently of the painting.
float aeDust(float2 p, float t, float density)
{
    p.y += .04*sin(9*p.x - .41*t + 4*p.y);
    float2 grid = (p - float2(.024*t, .007*t)) * density;
    float3 seed = aeSeed(floor(grid));
    float2 d = (frac(grid) - .18 - .64*seed.xy) * 12;
    float blink = .5 + .5*sin(t*(1 + seed.x*2) + 51*seed.y);
    float r2 = dot(d,d);
    return seed.z*seed.z * (.12 + blink*blink) * (exp2(-r2*4) + .15*exp2(-r2*.35));
}

// A skewed triangular sliver rolls in depth, catches light, then erodes into sparks.
float3 aeGlass(float2 p, float t, float3 hue)
{
    float2 grid = (p - float2(t*.017, t*.008)) * 6.2;
    float3 seed = aeSeed(floor(grid) + 13);
    float age = frac(seed.x + t*(.065 + .045*seed.z));
    float2 d = frac(grid) - .5 + .44*(seed.yz - .5);
    d = aeTurn(d, seed.z*39 + t*(seed.x-.5));
    float roll = cos(t*.94 + seed.y*22);
    float span = .072 + .14*seed.z*seed.z;
    float width = .16 + .32*abs(roll);
    d /= span;
    d.y /= width;
    float edge = min(d.x + .62, (1-d.x)*.54 - abs(d.y + .16*d.x));
    float cut = d.x + 2.15 - 3.1*age + .08*sin(34*d.y + t);
    float aa = .0055 / (span*width);
    float mask = smoothstep(-aa,aa,edge) * smoothstep(-.08,.08,cut);
    float rim = exp2(-abs(edge)*1.5/aa) + exp2(-abs(cut)*11);
    float facet = step(d.y, .3*d.x-.3);
    float shine = pow(saturate(1-abs(roll-.35)), 6);
    float3 glint = lerp(hue, float3(.94,.91,1), .2 + .62*shine);
    float3 glass = glint * mask * (.075 + .14*facet + shine*.4 + .56*rim);
    glass += hue * .084 * exp2(-dot(d,d*float2(2,1))) * smoothstep(-.22,.17,cut);
    float2 fleck = float2(cut + .18, d.y + .16*d.x);
    glass += glint * .85 * exp2(-dot(fleck,fleck)*65) * smoothstep(.44,.75,age);
    return glass * smoothstep(0,.2,age) * (1-smoothstep(.85,1,age));
}

// Narrow interference filaments skirt the four painted banks of the void.
float aeStrand(float2 p, float t, float phase)
{
    float x = p.x;
    float wave = x*13 - t*1.2 + phase;
    float y = x*(1.01 + .15*sin(wave*.53) + .06*sin(wave*1.6));
    y += .023*sin(wave + .3*t) + .012*sin(x*47-t*1.6+phase);
    float d = abs(p.y-y);
    float crest = .5 + .5*cos(x*19 - t*2.3 + phase);
    return (.10 + .65*crest*crest) * (exp2(-d*740) + .19*exp2(-d*90));
}

float3 aether(float2 uv, float seconds)
{
    float3 art = plate(uv);
    float right = step(.5, uv.x);
    float t = seconds*(1 + .14*right) + right*7.3;
    float2 origin = lerp(float2(.027,.545), float2(.942,.54), right);
    float2 p = (uv-origin)*float2(1.77778*(1-2*right),1);
    float3 hue = lerp(float3(.19,.83,1),float3(1,.29,.68),right);
    float outer = max(abs(uv.x-.5)*2, abs(uv.y-.5)*1.56);
    float veil = smoothstep(.35,.88,outer) * smoothstep(0,.145,abs(uv.x-.5));
    float radius = length(p);
    float ripple = radius*22 - 1.98*t + 1.2*sin(10*p.y + t*.6);
    float pulse = .5 + .5*cos(ripple);
    float surge = .5 + .5*sin(1.48*t + sin(t*.73));
    float pigment = max(art.r, max(art.g,art.b));
    float3 light = art * veil * (.43*pulse*pulse - .12);
    light += hue * (.08 + .27*surge) * exp2(-radius*12) * veil;
    light += hue * pigment * pulse * pulse * .24 * veil;
    if (veil > 0)
    {
        float2 bank = float2(p.x, abs(p.y));
        float phase = p.y < 0 ? 2.8 : .4;
        float threads = aeStrand(bank,t,phase) + .6*aeStrand(bank,t+.42,phase+.55);
        float3 layer = hue * threads * (1-smoothstep(.22,.53,p.x));
        layer += aeGlass(p,t,hue);
        layer += lerp(hue, float3(1,1,1), .43) * (aeDust(p,t,18) + .58*aeDust(p,t*.52,35));
        light += layer * veil;
    }
    return saturate(art + light);
}
