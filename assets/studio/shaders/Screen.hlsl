#include "Common.hlsli"

struct ScreenVertex
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD;
};

ScreenVertex ScreenVS(uint id : SV_VertexID)
{
    ScreenVertex o;
    o.uv = float2((id<<1)&2,id&2);
    o.pos = float4(o.uv*float2(2,-2)+float2(-1,1),0,1);
    return o;
}

float4 SkyPS(ScreenVertex i) : SV_TARGET
{
    if (Viewport.z>0) return float4(0,0,0,1);
    float3 ray = normalize(unproject(i.uv,.85) - EyeClock.xyz);
    float h = saturate(ray.y);
    float dusk = 1-abs(HazeTime.w-1);
    float night = saturate(HazeTime.w-1);
    float3 horizon = HazeTime.rgb;
    float3 sky = lerp(horizon, SkyWind.rgb, saturate(pow(h,.66)*1.63));
    float glow = max(0,dot(ray,Sun.xyz));
    sky += SunFog.rgb*(pow(glow,8)*.21+pow(glow,80)*.41+smoothstep(.9996,.99983,glow)*2.3);
    if (h > .001)
    {
        float2 p = ray.xz / (.16+h) * 2.1;
        p.x += EyeClock.w*.015*SkyWind.w;
        float detail = fbm(p*2.65);
        float density = fbm(p+detail*.22)+.16*(detail-.45)+(Weather.y-.5)*.35;
        float cloud = smoothstep(.50,.62,density)*smoothstep(.015,.145,h);
        float3 cloudColor = lerp(float3(.64,.81,.93),float3(1.42,1.38,1.27),saturate(detail*1.35+.15));
        cloudColor *= lerp(1,float3(1,.54,.34),dusk);
        cloudColor *= lerp(1,float3(.07,.093,.16),night);
        float2 stars = ray.xy / (.5+abs(ray.z))*330;
        sky += night*step(.997,hash(floor(stars)))*smoothstep(.36,.01,length(frac(stars)-.5));
        sky = lerp(sky,cloudColor,cloud*.94);
    }
    return float4(lerp(sky,horizon,Weather.z*.54),1);
}

float3 sampleColor(float2 uv)
{
    return ColorBuffer.SampleLevel(LinearClamp,uv,0).rgb;
}

float luma(float3 c) { return dot(c,float3(.299,.587,.114)); }

float3 edgeFilter(float2 uv, float3 center)
{
    float2 pixel = Viewport.xy;
    float nw = luma(sampleColor(uv - pixel));
    float se = luma(sampleColor(uv + pixel));
    float ne = luma(sampleColor(uv + float2(pixel.x,-pixel.y)));
    float sw = luma(sampleColor(uv + float2(-pixel.x,pixel.y)));
    float lo = min(min(nw,se),min(ne,sw));
    float hi = max(max(nw,se),max(ne,sw));
    if (hi-lo < max(.014,hi*.13)) return center;
    float2 axis = float2(sw+se-nw-ne,nw+sw-ne-se);
    float scale = min(abs(axis.x),abs(axis.y)) + max(.006,(nw+se+sw+ne)*.032);
    axis = clamp(axis/scale,-6,6) * pixel;
    float3 a = .5*(sampleColor(uv+axis/6)+sampleColor(uv-axis/6));
    float3 b = .5*a + .25*(sampleColor(uv+axis*.5)+sampleColor(uv-axis*.5));
    float value = luma(b);
    return lerp(center, value<lo || value>hi ? a : b, .82);
}

float3 beam(float3 ray, float distance)
{
    float t = EyeClock.w*.85;
    float3 direction = float3(cos(t),-.041,sin(t));
    float3 delta = Beacon.xyz-EyeClock.xyz;
    float along = dot(ray,direction);
    float lengthOnRay = (dot(ray,delta)-along*dot(direction,delta))/max(.001,1-along*along);
    float3 closest = clamp(lengthOnRay,0,distance)*ray - delta;
    float alongCone = dot(closest,direction);
    float width = .32+.081*max(alongCone,0);
    float axisDistance = length(closest-direction*alongCone);
    float glow = exp(-2.2*axisDistance*axisDistance/(width*width));
    return float3(1,.72,.23)*glow*smoothstep(-.3,.42,alongCone)*saturate(1-alongCone/36)*.68;
}

float particles(float2 uv, float t, float amount, bool snow)
{
    float f = 0;
    [unroll] for (int layer=0;layer<3;layer++)
    {
        float scale = 32+layer*14;
        float2 cell = uv*float2(scale*1.6,snow?scale:scale*.26);
        cell.x += (snow ? sin(uv.y*4+t)*.64 : uv.y*3) - t*.54;
        cell.y -= t*(snow?2.8:14)*(1+layer*.33);
        float seed = hash(floor(cell));
        float2 delta = frac(cell)-float2(.22+.55*seed,.5);
        if (!snow) delta.y *= .11;
        f += (1-smoothstep(.01,.084,length(delta)))*step(1-amount*.28,seed);
    }
    return f;
}

float4 PostPS(ScreenVertex i) : SV_TARGET
{
    float2 uv = i.uv;
    float z = Depth.Load(int3(i.pos.xy,0));
    float3 world = unproject(uv,z);
    float3 ray = world-EyeClock.xyz;
    float d = length(ray);
    float3 raw = sampleColor(uv);
    if (Viewport.z==5) return float4(saturate(d/65).xxx,1);
    if (Viewport.z==2) return float4(pow(saturate(raw),1.0/2.2),1);
    if (Viewport.z>0) return float4(raw,1);
    float3 c = edgeFilter(uv,raw);
    if (Beacon.w>0) c += beam(ray/max(.001,d),d);
    if (HazeTime.w>0 || Beacon.w>0)
    {
        float3 glow = 0;
        [unroll] for (int j=0;j<12;j++)
        {
            float2 offset = float2(cos(j*2.4),sin(j*2.4))*(2+.7*j)*Viewport.xy;
            glow += max(0,sampleColor(uv+offset)-1);
        }
        c += glow*.021;
    }
    if (Weather.z>0) c += particles(uv,EyeClock.w,Weather.z,false)*.27;
    if (Weather.w>0) c += particles(uv,EyeClock.w,Weather.w,true)*.77;
    c *= Viewport.w * (1-.32*dot(uv-.5,uv-.5));
    c = max(0,(c-.18)*1.05+.18);
    // Soft shoulder retains the warm highlights on white plaster and sails.
    c = c / (1 + max(0,c-.58)*.68);
    return float4(pow(saturate(c),1.0/2.2),1);
}
