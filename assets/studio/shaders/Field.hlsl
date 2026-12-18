// Two texels per feature. Positive radii describe reefs, negative radii describe contact shadows.
Texture2D<float4> Features : register(t0);
RWTexture2D<float2> Map : register(u0);
cbuffer FieldParams : register(b0)
{
    float4 Domain;
    uint FeatureCount;
    uint Resolution;
    float2 Padding;
};

[numthreads(8,8,1)]
void FieldCS(uint3 id : SV_DispatchThreadID)
{
    float2 pos = Domain.xy + (id.xy + 0.5) / Resolution * Domain.zw;
    float distance = 40, occlusion = 0;
    for (uint i = 0; i < FeatureCount; ++i)
    {
        float4 item = Features.Load(int3(0, i, 0));
        float2 delta = pos - item.xy;
        if (item.z > 0) distance = min(distance, length(delta) - item.z);
        else
        {
            float2 axis = Features.Load(int3(1, i, 0)).xy;
            float2 p = float2(dot(delta, axis), dot(delta, float2(-axis.y,axis.x))) / abs(item.zw);
            occlusion = max(occlusion, 1 - smoothstep(0.30, 1, length(p)));
        }
    }
    Map[id.xy] = float2(distance, occlusion);
}
