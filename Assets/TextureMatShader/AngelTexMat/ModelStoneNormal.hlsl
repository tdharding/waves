// Model Texturing Tool: the normal a NomKabar Stone group is lit by — its stone type's normal map
// groups, baked by the tool into the model's Stone Normal Map on the shade map's own layout (UV1).
//
// The map holds the bent normal against a frame made of the map itself: which way map u and map v
// run across the face, laid flat against the surface's normal. The bake works that frame out off
// the rest pose, and here it is worked out off the posed world position, so the relief turns with
// the bones and needs no tangents on the mesh. Flat (0.5, 0.5, 1) — every face that isn't stone,
// and the default when no map has been baked — leaves the normal as it is.

#ifndef MODEL_STONE_NORMAL_INCLUDED
#define MODEL_STONE_NORMAL_INCLUDED

void ModelStoneNormal_float(float4 Packed, float2 MapUV, float3 WorldNormal, float3 WorldPos, out float3 Normal)
{
    float3 n = normalize(WorldNormal);

    // Taken up front, unconditionally: derivatives inside a branch are undefined.
    float3 dp1 = ddx(WorldPos);
    float3 dp2 = ddy(WorldPos);
    float2 du1 = ddx(MapUV);
    float2 du2 = ddy(MapUV);

    // How map u and map v change across the face, flat against n. The determinant's size cancels
    // in the scaling below; its sign keeps the frame the right way round on a face seen from behind.
    float3 c2  = cross(dp2, n);
    float3 c1  = cross(n, dp1);
    float  det = dot(dp1, c2);
    float3 t   = c2 * du1.x + c1 * du2.x;
    float3 b   = c2 * du1.y + c1 * du2.y;
    float  len = max(dot(t, t), dot(b, b));

    float3 ts = Packed.xyz * 2.0 - 1.0;
    Normal = n;
    if (abs(det) < 1e-20 || len < 1e-20 || dot(ts.xy, ts.xy) < 1e-6 || ts.z <= 0.0) return;

    float k = (det < 0.0 ? -1.0 : 1.0) * rsqrt(len);
    float3 bent = ts.x * t * k + ts.y * b * k + ts.z * n;
    Normal = dot(bent, bent) > 1e-8 ? normalize(bent) : n;
}

void ModelStoneNormal_half(half4 Packed, half2 MapUV, half3 WorldNormal, float3 WorldPos, out half3 Normal)
{
    float3 o;
    ModelStoneNormal_float(Packed, MapUV, WorldNormal, WorldPos, o);
    Normal = (half3)o;
}

#endif
