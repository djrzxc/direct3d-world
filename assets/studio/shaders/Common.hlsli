cbuffer Frame : register(b0)
{
    row_major float4x4 ViewProjection;
    row_major float4x4 InverseVP;
    row_major float4x4 ShadowVP;
    float4 EyeClock;    // xyz eye, seconds
    float4 Sun;         // surface-to-light and energy
    float4 SunFog;      // key colour and density
    float4 SkyWind;
    float4 HazeTime;    // 0 day, 1 dusk, 2 night
    float4 Upper;
    float4 Lower;
    float4 Shallows;
    float4 Deep;
    float4 Domain;
    float4 Viewport;    // reciprocal size, output mode, exposure
    float4 Weather;     // wind waves, cloud cover, rain, snow
    float4 Beacon;
    float4 Lamps[8];
};

Texture2D<float> Shadow : register(t0);
Texture2D<float2> Field : register(t1);
Texture2D<float4> BaseMap : register(t2);
Texture2D<float4> ColorBuffer : register(t3);
Texture2D<float> Depth : register(t4);
SamplerState LinearClamp : register(s0);
SamplerComparisonState ShadowSampler : register(s1);
SamplerState LinearWrap : register(s2);

float hash(float2 p)
{
    float3 r = frac(float3(p.xyx) * float3(.1031,.1030,.0973));
    r += dot(r, r.yzx + 33.33);
    return frac((r.x + r.y) * r.z);
}

float noise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f*f*(3-2*f);
    return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x),
                lerp(hash(i + float2(0,1)), hash(i+1), f.x), f.y);
}

float fbm(float2 p)
{
    float value = 0;
    float amplitude = .53;
    [unroll] for(int j=0;j<5;j++)
    {
        value += amplitude * noise(p);
        p = float2(1.76*p.x + 1.01*p.y, -1.01*p.x + 1.76*p.y) + 7.3;
        amplitude *= .49;
    }
    return value;
}

float3 unproject(float2 uv, float z)
{
    float4 p = mul(float4(uv * float2(2,-2) + float2(-1,1), z, 1), InverseVP);
    return p.xyz / p.w;
}

float visibility(float3 world, float3 normal)
{
    // Offset at glancing angles by the projected width of the PCF footprint.
    float texel = max(12, max(Domain.z,Domain.w)*1.09)/2048;
    float alignment = saturate(dot(normal,Sun.xyz));
    float bias = texel * (0.16 + 2.02 * sqrt(1 - alignment * alignment));
    float4 clip = mul(float4(world + normal * bias, 1), ShadowVP);
    float2 uv = .5 + clip.xy * float2(.5,-.5);
    if (any(uv <= 0) || any(uv >= 1) || clip.z < 0 || clip.z > 1) return 1;
    float depth = clip.z - .00008;
    float sum = 0;
    [unroll] for (int i=-1; i<=1; i+=2)
    [unroll] for (int j=-1; j<=1; j+=2)
        sum += Shadow.SampleCmpLevelZero(ShadowSampler, uv + float2(i,j)*.00034, depth);
    return sum * .25;
}

float2 fieldAt(float2 xz)
{
    float2 uv = (xz - Domain.xy) / Domain.zw;
    return any(uv < 0) || any(uv > 1) ? float2(30,0) : Field.SampleLevel(LinearClamp,uv,0);
}

float3 fog(float3 c, float d)
{
    float density = SunFog.a * d;
    return lerp(c, HazeTime.rgb, saturate(1-exp(-density*(.25 + density))));
}
