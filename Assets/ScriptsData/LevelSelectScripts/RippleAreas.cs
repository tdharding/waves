using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The lakes' Ripple Areas, as the water's shader and the boat both need them.
///
/// The shader draws the waves (RiverEdgeRipples.hlsl, RiverRippleAreaSum) and the boat rides
/// them (LevelSelectBoatControl.TrySampleSurface). Both read the SAME wave, worked out the same
/// way from the same numbers, so what the boat bobs on is what's drawn under it: the areas and
/// each one's <see cref="RippleAreaPreset"/> from <see cref="Push"/>, every frame from
/// LevelSelectDesignerData.ApplyAesthetics. An area with no preset has no waves.
///
/// One area's wave at a point is -1 in a trough to +1 on a crest, at full strength inside its Fade
/// Radius, easing away to nothing at its Radius. The shader lights it — Up Brightness on the
/// crests, Down Brightness in the troughs, and the tilted normal (Normal Strength) in the Level
/// Select Light, all from the water preset's Lake Ripple Areas, the same for every area — and lifts the lake's water by it times Wave Height in the vertex stage
/// (RiverRippleAreaDisplace); the boat rises and falls by the same, off the water's collider,
/// which stays flat. Where areas overlap they're held to one wave's worth.
/// </summary>
public static class RippleAreas
{
    /// <summary>How many areas reach the shader. Must match RIVER_RIPPLE_AREA_MAX in
    /// RiverEdgeRipples.hlsl — a global array's length is fixed by its first push.</summary>
    public const int MaxAreas = 32;

    private const float RadialKind = 1f;
    private const float LinearKind = 2f;

    private static readonly int AId     = Shader.PropertyToID("_RiverRippleAreaA");
    private static readonly int BId     = Shader.PropertyToID("_RiverRippleAreaB");
    private static readonly int CId     = Shader.PropertyToID("_RiverRippleAreaC");
    private static readonly int DId     = Shader.PropertyToID("_RiverRippleAreaD");
    private static readonly int CountId = Shader.PropertyToID("_RiverRippleAreaCount");

    // (middle x, z, Radius, Fade Radius), (kind: 0 none, 1 radial, 2 linear; direction x, z; Normal Softness),
    // (Spacing, Speed, Distort Strength, Distort Scale), (Up, Down, Wave Height, Normal Strength).
    private static readonly Vector4[] _a = new Vector4[MaxAreas];
    private static readonly Vector4[] _b = new Vector4[MaxAreas];
    private static readonly Vector4[] _c = new Vector4[MaxAreas];
    private static readonly Vector4[] _d = new Vector4[MaxAreas];
    private static int  _count;
    private static bool _anyHeight;
    private static string _dbgLast;   // TEMP [RippleAreaDebug]

    /// <summary>Every lake's areas, each with its preset's numbers, into the shader's globals —
    /// and kept here for the boat.</summary>
    public static void Push(List<LevelSelectDesignerData.DesignerLake> lakes, RiverEdgeRippleSettings water)
    {
        // How every area is lit — the same for all of them, whatever preset each wears: the
        // water preset's Lake Ripple Areas (or the River Tuner's while it is driving).
        var lit = RiverEdgeRippleSettings.Showing(water);
        int n = 0;
        _anyHeight = false;
        var dbg = new System.Text.StringBuilder();   // TEMP [RippleAreaDebug] 2026-11-22
        if (lakes != null)
            foreach (var lake in lakes)
            {
                if (lake?.rippleAreas == null) continue;
                foreach (var area in lake.rippleAreas)
                {
                    if (area == null || n >= MaxAreas) continue;
                    var look = RippleAreaPreset.Showing(area.preset);
                    dbg.Append($"\n  lake={lake.name} id={area.id} type={area.type} angle={area.angle:F1} pos={area.positionXZ} " +
                               $"radius={area.radius:F2} fade={area.fadeRadius:F2} preset={(area.preset != null ? area.preset.name : "NULL")} " +
                               (look == null ? "-> SKIPPED (no preset)" :
                               $"look={look.name} spacing={look.spacing:F3} speed={look.speed:F3} distort={look.distortStrength:F3}/{look.distortScale:F3} " +
                               $"up={lit.rippleAreaUpBrightness:F3} down={lit.rippleAreaDownBrightness:F3} height={look.waveHeight:F4} normal={lit.rippleAreaNormalStrength:F3} slot={n}"));
                    if (look == null) continue;   // no preset, no waves

                    float radius = Mathf.Max(0.01f, area.radius);
                    float a      = area.angle * Mathf.Deg2Rad;
                    _a[n] = new Vector4(area.positionXZ.x, area.positionXZ.y, radius,
                                        Mathf.Clamp(area.fadeRadius, 0f, radius));
                    _b[n] = new Vector4(area.type == LevelSelectDesignerData.RippleAreaType.Linear ? LinearKind : RadialKind,
                                        Mathf.Cos(a), Mathf.Sin(a), Mathf.Clamp01(lit.rippleAreaNormalSoftness));
                    _c[n] = new Vector4(look.spacing, look.speed, look.distortStrength, look.distortScale);
                    _d[n] = new Vector4(lit.rippleAreaUpBrightness, lit.rippleAreaDownBrightness, look.waveHeight,
                                        lit.rippleAreaNormalStrength);
                    if (Mathf.Abs(look.waveHeight) > 1e-6f) _anyHeight = true;
                    n++;
                }
            }

        for (int i = n; i < MaxAreas; i++) { _a[i] = Vector4.zero; _b[i] = Vector4.zero; _c[i] = Vector4.zero; _d[i] = Vector4.zero; }
        _count = n;

        // TEMP [RippleAreaDebug]: logs only when an area's numbers change, so not every frame.
        string dbgText = $"[RippleAreaDebug] pushed {n} area(s), play={Application.isPlaying}" + dbg;
        if (dbgText != _dbgLast) { _dbgLast = dbgText; Debug.Log(dbgText); }

        Shader.SetGlobalVectorArray(AId, _a);
        Shader.SetGlobalVectorArray(BId, _b);
        Shader.SetGlobalVectorArray(CId, _c);
        Shader.SetGlobalVectorArray(DId, _d);
        Shader.SetGlobalFloat(CountId, n);
    }

    /// <summary>How far the water rises (or falls, negative) at a point for the boat: every area's
    /// wave times its Wave Height. 0 outside every area. On the shader's clock, _Time.y, which URP
    /// sets from Time.time in play — and from the editor's own clock out of play, so this is 0 out
    /// of play, where the designer stands the boat's start on the flat water.</summary>
    public static float HeightAt(Vector3 at)
    {
        if (!Application.isPlaying || _count == 0 || !_anyHeight) return 0f;
        return Sum(new Vector2(at.x, at.z), Time.time);
    }

    // TEMP wave-sync debug (2026-11-21): the areas a point is in, with each one's Spacing, Speed and
    // Wave Height, for LevelSelectBoatControl's debugWaveSync log. Remove with that log.
    public static string DebugDescribe(Vector2 p)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < _count; i++)
        {
            Vector4 a = _a[i];
            if (_b[i].x < 0.5f) continue;
            if ((p - new Vector2(a.x, a.y)).sqrMagnitude >= a.z * a.z) continue;
            sb.Append($"[area {i} {(_b[i].x > 1.5f ? "Linear" : "Radial")} spacing={_c[i].x:F3} speed={_c[i].y:F3} " +
                      $"height={_d[i].z:F4} radius={a.z:F2} fade={a.w:F2}] ");
        }
        return sb.Length > 0 ? sb.ToString() : "[no area]";
    }

    /// <summary>
    /// The water's height at a point — RiverRippleAreaSum's Height in RiverEdgeRipples.hlsl, line
    /// for line. Change one, change the other.
    /// </summary>
    public static float Sum(Vector2 p, float time)
    {
        if (_count == 0) return 0f;

        float total = 0f, height = 0f;
        for (int i = 0; i < _count; i++)
        {
            Vector4 a = _a[i];
            if (_b[i].x < 0.5f) continue;
            Vector2 d = p - new Vector2(a.x, a.y);
            if (d.sqrMagnitude >= a.z * a.z) continue;

            float w = One(i, p, time);
            total  += w;
            height += w * _d[i].z;
        }
        return height / Mathf.Max(Mathf.Abs(total), 1f);
    }

    // RiverRippleAreaOne: one area's wave at a point, times how far in the point is.
    private static float One(int i, Vector2 p, float time)
    {
        Vector4 a = _a[i], b = _b[i], c = _c[i];

        Vector2 d    = p - new Vector2(a.x, a.y);
        float   dist = d.magnitude;
        if (dist >= a.z) return 0f;

        float spacing = Mathf.Max(c.x, 1e-3f);
        float travel  = time * c.y / spacing;
        float wander  = Wander(p, c.z, c.w);

        float h = 1f - Mathf.Clamp01((dist - a.w) / Mathf.Max(a.z - a.w, 1e-4f));
        float s = (b.x > 1.5f ? d.x * b.y + d.y * b.z : dist) / spacing + wander - travel;
        return Mathf.Cos(s * 2f * Mathf.PI) * SmootherStep(h);
    }

    /// <summary>How far a point's waves are bent, in wave spacings — the noise the shader bends
    /// them by. The designer's map draws the crests from this too.</summary>
    public static float Wander(Vector2 p, float distortStrength, float distortScale)
        => Mathf.Abs(distortStrength) > 1e-4f ? GradientNoise(p * distortScale) * distortStrength : 0f;

    /// <summary>RiverEdgeSmootherStep — how an area's waves ease out from its Fade Radius to its Radius.</summary>
    public static float SmootherStep(float h) => h * h * h * (h * (h * 6f - 15f) + 10f);

    // ── The shader's own helpers, as C# ─────────────────────────────

    // HLSL frac and fmod: fmod keeps the sign of x, as C#'s % does.
    private static float Frac(float x) => x - Mathf.Floor(x);

    // RiverEdgeNoiseDir.
    private static Vector2 NoiseDir(Vector2 p)
    {
        p = new Vector2(p.x % 289f, p.y % 289f);
        float x = ((34f * p.x + 1f) * p.x) % 289f + p.y;
        x = ((34f * x + 1f) * x) % 289f;
        x = Frac(x / 41f) * 2f - 1f;
        return new Vector2(x - Mathf.Floor(x + 0.5f), Mathf.Abs(x) - 0.5f).normalized;
    }

    // RiverEdgeGradientNoise — Shader Graph's gradient noise.
    private static float GradientNoise(Vector2 p)
    {
        Vector2 ip = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));
        Vector2 fp = p - ip;

        float d00 = Vector2.Dot(NoiseDir(ip),                    fp);
        float d01 = Vector2.Dot(NoiseDir(ip + new Vector2(0f, 1f)), fp - new Vector2(0f, 1f));
        float d10 = Vector2.Dot(NoiseDir(ip + new Vector2(1f, 0f)), fp - new Vector2(1f, 0f));
        float d11 = Vector2.Dot(NoiseDir(ip + new Vector2(1f, 1f)), fp - new Vector2(1f, 1f));

        fp = new Vector2(SmootherStep(fp.x), SmootherStep(fp.y));
        return Mathf.Lerp(Mathf.Lerp(d00, d10, fp.x), Mathf.Lerp(d01, d11, fp.x), fp.y);
    }
}
