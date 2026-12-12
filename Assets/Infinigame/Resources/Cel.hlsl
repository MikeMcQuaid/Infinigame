#ifndef INFINIGAME_CEL
#define INFINIGAME_CEL

// Give the edge of each tone a pixel of softness, even on a small, fast-moving subject.
float CelLight(float light)
{
    float width = clamp(fwidth(light), 0.009, 0.16);
    const float3 stops = float3(0.16, 0.47, 0.79);
    float3 bands = smoothstep(stops - width, stops + width, light);
    return dot(bands, float3(0.28, 0.33, 0.39));
}

#endif
