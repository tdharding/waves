using UnityEngine;

/// <summary>
/// A section heading on a settings class, drawn exactly like [Header] in an ordinary inspector.
///
/// The difference is that a tuner can read it: the Level Select River Tuner groups the fields
/// under each one into a fold out of its own, and hides the heading itself while it draws
/// (TunerSectionDrawer.Hidden) so the title is not shown twice.
/// </summary>
[System.AttributeUsage(System.AttributeTargets.Field, Inherited = true, AllowMultiple = false)]
public class TunerSectionAttribute : PropertyAttribute
{
    public readonly string title;

    public TunerSectionAttribute(string title)
    {
        this.title = title;
        order      = -1; // first, as a Header is, so it sits above the field's other decorators
    }
}
