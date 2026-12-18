#include "Common.hlsli"
#include "Ocean.hlsli"

cbuffer Object : register(b1)
{
    float4 Material; // surface kind, switched on, base texture, batch ID
    float4 Pivot;    // boat centre and floating flag
};

struct Vertex
{
    float3 pos : POSITION;
    float3 normal : NORMAL;
    float3 color : COLOR;
    float2 uv : TEXCOORD0;
    float4 anchor : INSTANCE0;
    float4 tint : INSTANCE1;
};

struct Surface
{
    float4 clip : SV_POSITION;
    float3 pos : POSITION;
    float3 normal : NORMAL;
    float3 color : COLOR;
    float2 uv : TEXCOORD0;
};

float2 rotate2(float2 value, float angle)
{
    float s,c;
    sincos(angle,s,c);
    return float2(c*value.x+s*value.y, -s*value.x+c*value.y);
}

Surface WorldVS(Vertex v)
{
    float3 p = v.pos;
    float3 n = v.normal;
    float3 color = v.color;
    float t = EyeClock.w;
    int kind = (int)Material.x;
    if (kind==4 || kind==5)
    {
        p.xz = rotate2(p.xz, v.tint.w);
        float wave = sin(dot(v.anchor.xz, float2(.93,.86)) + t * 2.4);
        p.x += (.16 + .12 * wave) * max(0,p.y) * SkyWind.w;
        p = v.anchor.xyz + p * v.anchor.w;
        if (kind==4 || v.uv.x>.5) color *= v.tint.rgb;
    }
    if (kind==1) p.x += sin(p.z*.87+p.y+t*1.68) * SkyWind.w * .048;
    if (kind==6)
    {
        float angle = v.tint.w+t*.18;
        p.y += sin(t*4.7+v.tint.w)*.25*abs(p.x);
        p.xz = rotate2(p.xz,angle+1.57);
        p += v.anchor.xyz + float3(sin(angle)*v.anchor.w,sin(3*angle),12*cos(angle));
    }
    if (kind==7) p.y += Weather.x * (.062*sin(p.x*1.7+p.z*.81+t*1.61)+.039*sin(p.z*2.1-t));
    if (Pivot.w>0)
    {
        p.xy = Pivot.xy + rotate2(p.xy - Pivot.xy, .027*sin(t*1.47));
        p.y += .073*sin(t*1.45);
    }
    Surface o;
    o.clip=mul(float4(p,1),ViewProjection);
    o.pos=p;
    o.normal=n;
    o.color=color;
    o.uv=v.uv;
    return o;
}

float4 ShadowVS(Vertex v) : SV_POSITION
{
    return mul(float4(WorldVS(v).pos,1),ShadowVP);
}

float4 WorldPS(Surface i) : SV_TARGET
{
    float3 n = normalize(i.normal);
    float3 p = i.pos;
    float d = length(EyeClock.xyz - p);
    float3 view = (EyeClock.xyz - p) / max(.001,d);
    int kind = (int)Material.x;
    float3 base = i.color;
    if (Material.z>0)
    {
        float4 paint = BaseMap.Sample(LinearWrap,i.uv);
        clip(paint.a - .45);
        base *= paint.rgb;
    }
    float lit = visibility(p,n);
    float2 ground = fieldAt(p.xz);
    if (kind==8 || kind==13 || kind==9)
        base *= .87+.21*noise(i.uv*3.0)+.085*noise(i.uv*46);
    if (kind==10) base *= .83+.24*noise(i.uv*float2(24,2));
    if (kind==7) base = lerp(Deep.rgb,Shallows.rgb,1-smoothstep(.5,8,ground.x));
    if (Viewport.z==1) return float4(n*.5+.5,1);
    if (Viewport.z==2) return float4(base,1);
    if (Viewport.z==3) return float4(frac(Material.w * float3(.37,.61,.17)),1);
    if (Viewport.z==4) return float4(lit.xxx,1);
    if (kind==7) return float4(ocean(p,view,d),1);

    float wrap = (kind==1 || kind==4 || kind==5) ? .34 : .035;
    float direct = saturate((dot(n,Sun.xyz)+wrap)/(1+wrap));
    float3 ambient = lerp(Lower.rgb, Upper.rgb, n.y*.5+.5);
    float3 color = base * (ambient + SunFog.rgb*Sun.a*direct*lit);
    if (kind==8 || kind==13 || kind==4 || kind==5) color *= 1-.39*ground.y;
    if (kind==11 || kind==2 || kind==12)
    {
        float gloss = pow(saturate(dot(n,normalize(view+Sun.xyz))),kind==12 ? 22 : 65);
        color += SunFog.rgb*Sun.a*lit*gloss * (kind==11 ? .35 : .078);
    }
    if (kind==2 || kind==3)
    {
        float3 off = kind==2 ? lerp(base*.40, float3(.11,.29,.32),.6) : base;
        float3 emission = kind==2 ? float3(2.5,1.03,.19) : float3(6,3.8,1.47);
        color = Material.y>0 ? emission : off*(ambient+.65*SunFog.rgb*Sun.a*lit);
    }
    [unroll] for(int j=0;j<8;j++)
    {
        float3 delta = Lamps[j].xyz-p;
        float dist2 = dot(delta,delta);
        float power = Lamps[j].w * saturate(1-dist2*.039) / (.42+dist2);
        color += base * float3(1,.44,.10)*power*(.28+.72*saturate(dot(n,normalize(delta+.0001))));
    }
    if (Weather.w>0) color = lerp(color, Upper.rgb*1.35, Weather.w*smoothstep(.39,.91,n.y));
    return float4(fog(color,d),1);
}
