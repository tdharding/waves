using UnityEditor;
using UnityEngine;

/// <summary>
/// The Soul Fish Figure's Inspector: the Soul slot claims the soul it is given and frees the one
/// it replaces — the same swap a pool's soul slots make — then everything else as usual.
/// </summary>
[CustomEditor(typeof(SoulFishFigure))]
public class SoulFishFigureEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        var id = serializedObject.FindProperty("figureId");
        if (string.IsNullOrEmpty(id.stringValue)) id.stringValue = System.Guid.NewGuid().ToString("N");

        var soul   = serializedObject.FindProperty(nameof(SoulFishFigure.soul));
        var picked = SoulClaim.Slot(
            new GUIContent("Soul", "Which soul this fish is. Picking one claims it, as a pool's soul " +
                                   "slots do, so no level or pool is handed it too; the soul it replaces is freed."),
            soul.objectReferenceValue as SoulData, "soulfishfigure:" + id.stringValue);
        soul.objectReferenceValue = picked;

        DrawPropertiesExcluding(serializedObject, "m_Script", nameof(SoulFishFigure.soul));
        serializedObject.ApplyModifiedProperties();
    }
}
