using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Blur Distance, shared by Camera Influence cameras, Camera Sequence shots and the Cm View preview: the
/// depth of field's lens (Aperture and Focal Length) worked out so that everything from Blur Distance back is
/// fully blurred, while the focus point stays sharp.
///
/// URP's Bokeh blur at a depth d in front of the camera is (1 - Focus / d) x Strength, held at 1 - the most it
/// blurs - where Strength = (Focal / Aperture) x (Focal / 1000) / (Focus - Focal / 1000), Focal in mm.
/// Full blur at Blur Distance X wants Strength = X / (X - Focus). The focus a camera is given is the same
/// however far off it stands, but Strength falls off with it: a camera focusing far away blurs little.
/// </summary>
public static class BlurDistanceLens
{
    // URP's own ranges for the two (ClampedFloatParameter on DepthOfField).
    const float MinAperture = 1f, MaxAperture = 32f;
    const float MinFocal    = 1f, MaxFocal    = 300f;

    /// <summary>How blurred the far distance is for this lens at this focus: 1 and over is fully.</summary>
    public static float Strength(float aperture, float focalLength, float focus)
    {
        float f   = focalLength / 1000f;
        float gap = focus - f;
        if (gap <= 1e-4f || aperture <= 0f) return 0f;
        return (focalLength / aperture) * f / gap;
    }

    /// <summary>The Strength a Blur Distance asks for at this focus. 0 when it asks nothing: off, or not behind the focus.</summary>
    public static float Wanted(float blurDistance, float focus)
    {
        if (blurDistance <= 0f || blurDistance <= focus + 0.001f) return 0f;
        return blurDistance / (blurDistance - focus);
    }

    /// <summary>
    /// A lens giving <paramref name="strength"/> at this focus: the own Focal Length kept and the Aperture opened
    /// or closed to suit; once the Aperture is at the end of its range the Focal Length goes too. Both held to
    /// what URP allows, so a strength out of reach gets as near as the lens goes.
    /// </summary>
    public static void Solve(float strength, float focus, float ownFocal, out float aperture, out float focalLength)
    {
        strength    = Mathf.Max(strength, 1e-5f);
        focalLength = Mathf.Clamp(ownFocal, MinFocal, MaxFocal);
        float f     = focalLength / 1000f;
        aperture    = focalLength * f / (strength * Mathf.Max(focus - f, 1e-4f));
        if (aperture >= MinAperture && aperture <= MaxAperture) return;

        // The Aperture held at the end of its range: Focal Length from f² + a·S·f − 1000·a·S·Focus = 0.
        aperture = Mathf.Clamp(aperture, MinAperture, MaxAperture);
        float aS = aperture * strength;
        focalLength = Mathf.Clamp((-aS + Mathf.Sqrt(aS * aS + 4000f * aS * Mathf.Max(focus, 0f))) * 0.5f,
                                  MinFocal, MaxFocal);
    }

    /// <summary>Puts the lens for <paramref name="strength"/> on a Depth of Field - always a copy or a one-render change, never an asset.</summary>
    public static void Apply(DepthOfField dof, float strength, float focus, float ownFocal)
    {
        if (dof == null) return;
        Solve(strength, focus, ownFocal, out float aperture, out float focalLength);
        dof.aperture.overrideState    = true;
        dof.aperture.value            = aperture;
        dof.focalLength.overrideState = true;
        dof.focalLength.value         = focalLength;
    }

    /// <summary>
    /// A Depth of Field's lens for Blur Distance at its own Focus Distance; with the blur asking nothing (off, or
    /// in front of the focus), the own lens put back.
    /// </summary>
    public static void Blur(DepthOfField dof, float blurDistance, float ownAperture, float ownFocal)
    {
        if (dof == null) return;
        float focus  = dof.focusDistance.value;
        float wanted = Wanted(blurDistance, focus);
        if (wanted > 0f)
        {
            Apply(dof, wanted, focus, ownFocal);
            return;
        }
        dof.aperture.value    = ownAperture;
        dof.focalLength.value = ownFocal;
    }

    /// <summary>A copy of <paramref name="source"/>, every override its own copy, never saved - the asset is never written.</summary>
    public static VolumeProfile CopyProfile(VolumeProfile source, string suffix)
    {
        var copy = ScriptableObject.CreateInstance<VolumeProfile>();
        copy.name      = source.name + suffix;
        copy.hideFlags = HideFlags.DontSave;
        foreach (var component in source.components)
        {
            var c = Object.Instantiate(component);
            c.hideFlags = HideFlags.DontSave;
            copy.components.Add(c);
        }
        copy.isDirty = true;
        return copy;
    }

    /// <summary>Throws away a <see cref="CopyProfile"/> and its overrides.</summary>
    public static void DestroyCopy(VolumeProfile copy)
    {
        if (copy == null) return;
        foreach (var component in copy.components)
            if (component != null) Object.DestroyImmediate(component);
        Object.DestroyImmediate(copy);
    }
}
