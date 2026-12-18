float3 ocean(float3 pos, float3 view, float d)
{
    float2 p = pos.xz;
    float t = EyeClock.w;
    float fade = 1-smoothstep(40,180,d);
    float edge = fieldAt(p).x;
    float broad = fbm(p*.35 + t*.07);
    float2 flow = p * float2(.96,3.2) + broad*1.1;
    float a = noise(flow + float2(.38,-.81)*t);
    float b = noise(flow*1.7 + float2(-.61,.77)*t);
    float c = noise(flow*4 + t*.53);
    float crest = a*.56 + b*.30 + c*.14;
    float shallow = 1-smoothstep(.5,8, edge+broad*2.65-1.35);
    float3 water = lerp(Deep.rgb,Shallows.rgb,shallow*.92);
    water *= 1 + fade*((crest-.5)*.7 + (broad-.5)*.6);
    float fresnel = pow(1-saturate(view.y),3);
    water = lerp(water,lerp(SkyWind.rgb,HazeTime.rgb,.55),fresnel*(.33+.17*crest));
    float curl = sin(edge*5-t*2.2 + broad*7);
    float foamLine = 1-smoothstep(.05,.64,edge-.36*curl + .9*(crest-.49));
    float foam = saturate(foamLine*.96 + (1-smoothstep(.8,3,edge))*smoothstep(.63,.9,crest)*.85);
    water = lerp(water,float3(.82,.98,1),foam*fade);
    float3 light = Upper.rgb*.71 + SunFog.rgb*Sun.a*.46;
    float glint = pow(saturate(dot(normalize(view.xz+.0001),-normalize(Sun.xz+.0001))),26);
    float streak = smoothstep(.86-glint*.26,.93-glint*.20,crest);
    water *= light * lerp(.67,1,visibility(pos,float3(0,1,0)));
    return fog(water + SunFog.rgb * Sun.a * streak * (1.3+3*glint) * fade, d);
}
