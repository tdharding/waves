using UnityEditor;
using UnityEngine;

/// <summary>
/// Claiming and freeing a soul for something that holds one outside a level — a Soul Fish Figure,
/// a boat's soul fish — the same way a pool's soul slots do: the claim is the SoulData's
/// `allocated` flag, and `allocatedToLevelID` names who holds it.
/// </summary>
public static class SoulClaim
{
    /// <summary>
    /// A Soul slot: picking a soul claims it under <paramref name="claimName"/> and frees the one it
    /// replaces. Warns when the soul shown is held by something else now. Returns the soul picked.
    /// </summary>
    public static SoulData Slot(GUIContent label, SoulData current, string claimName)
    {
        var picked = (SoulData)EditorGUILayout.ObjectField(label, current, typeof(SoulData), false);
        if (picked != current)
        {
            Release(current);
            Claim(picked, claimName);
        }

        var shown = picked;
        if (shown != null && shown.allocatedToLevelID != claimName)
            EditorGUILayout.HelpBox(string.IsNullOrEmpty(shown.allocatedToLevelID)
                                        ? "This soul has been freed since — pick it again to claim it."
                                        : "This soul is now claimed by " + shown.allocatedToLevelID + ".",
                                    MessageType.Warning);
        return picked;
    }

    public static void Claim(SoulData soul, string claimName)
    {
        if (soul == null) return;
        Undo.RecordObject(soul, "Claim Soul");
        soul.allocated          = true;
        soul.allocatedToLevelID = claimName;
        EditorUtility.SetDirty(soul);
    }

    public static void Release(SoulData soul)
    {
        if (soul == null) return;
        Undo.RecordObject(soul, "Free Soul");
        soul.allocated          = false;
        soul.allocatedToLevelID = "";
        EditorUtility.SetDirty(soul);
    }
}
