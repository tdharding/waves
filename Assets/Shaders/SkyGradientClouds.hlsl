// The sky of a SkyboxPreset (Tools > Level Design > Skybox Generator) in one direction: the
// gradient strip read by elevation, the clouds laid over it. Shared by the skybox shader
// (SkyboxGradientClouds.shader) and the water's reflection (LevelSelectReflection.hlsl, Sky), so the
// sky in the water is the sky overhead. The Distant Fade on the sky is the skybox's own, not here.
//
// The clouds are placed live: the generator writes each cloud's spot into cloudData and each one is
// drawn as a flat card facing the centre of the sky, cut from cloudAtlas. Later clouds in the list
// draw over earlier ones. The whole cloud layer turns about the vertical at panSpeed (deg/s).
//
// cloudData, one column per cloud:
//   row 0 = (azimuth rad, elevation rad, half width tan, half height tan)
//   row 1 = (atlas cell, -, -, -)

#ifndef SKY_GRADIENT_CLOUDS_INCLUDED
#define SKY_GRADIENT_CLOUDS_INCLUDED

#define SKY_MAX_CLOUDS 64

float3 SkyGradientClouds(float3 d,
                         TEXTURE2D_PARAM(gradientTex, gradientSampler),
                         TEXTURE2D_PARAM(cloudAtlas, atlasSampler),
                         TEXTURE2D(cloudData),
                         float cloudCount, float atlasGrid, float atlasPad, float panSpeed, float cloudOpacity)
{
    // Elevation, not height: even steps of the gradient cover even angles of sky.
    float t = asin(clamp(d.y, -1.0, 1.0)) / PI + 0.5;
    float3 col = SAMPLE_TEXTURE2D_LOD(gradientTex, gradientSampler, float2(t, 0.5), 0).rgb;

    // Turning the direction we look up from turns the cloud layer about the vertical.
    float s, c;
    sincos(radians(panSpeed * _Time.y), s, c);
    float3 r = float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z);

    int   count = (int)cloudCount;
    float grid  = max(atlasGrid, 1.0);

    [loop]
    for (int i = 0; i < SKY_MAX_CLOUDS; i++)
    {
        if (i >= count) break;

        float4 p    = LOAD_TEXTURE2D(cloudData, int2(i, 0));
        float  cell = LOAD_TEXTURE2D(cloudData, int2(i, 1)).x;

        float ce, se, ca, sa;
        sincos(p.y, se, ce);
        sincos(p.x, sa, ca);
        float3 fwd   = float3(sa * ce, se, ca * ce);
        float3 right = float3(ca, 0.0, -sa);
        float3 up    = cross(fwd, right);

        float fd = dot(r, fwd);
        if (fd <= 0.0) continue;

        float2 uv = float2(dot(r, right), dot(r, up)) / (fd * p.zw) * 0.5 + 0.5;
        if (any(uv < 0.0) || any(uv > 1.0)) continue;

        float2 cellXY = float2(fmod(cell, grid), floor(cell / grid));
        float2 auv    = (cellXY + lerp(atlasPad, 1.0 - atlasPad, uv)) / grid;
        float4 cloud  = SAMPLE_TEXTURE2D_LOD(cloudAtlas, atlasSampler, auv, 0);

        col = lerp(col, cloud.rgb, cloud.a * cloudOpacity);
    }
    return col;
}

#endif
