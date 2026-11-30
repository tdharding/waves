using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// What only GENERATE used to put in the scene, now done as it changes:
///
///   the boat ............ stood at its start as soon as the start is set or cleared (Setup &gt;
///                         SetBoatStartingPosition, Back to main river), the angel stood on her
///                         perch looking to it.
///   the angel ........... stood on the Start Here perch whenever that perch moves or another one
///                         becomes it — wherever it changed (a marker, a tower, a tree).
///   the script objects .. deployed and wired as soon as one of their prefabs is set in Setup.
///
/// Under Lock Generate each goes on the Changes list instead ("Boat + Angel", "Script Objects").
/// </summary>
public partial class LevelDesigner
{
    private const string PlaceBoatKind     = "PlaceBoatAtStart";
    private const string PlaceAngelKind    = "PlaceAngelOnStartPerch";
    private const string DeployScriptsKind = "DeploySceneObjects";

    /// <summary>The boat stood at its start, and the angel on her perch looking to it.</summary>
    private void PlaceBoatLive()
    {
        if (HeldByGenerateLock(PlaceBoatKind)) return;
        PlaceBoatAtStart();
        PlaceAngelOnStartPerch();
        _angelPlacedFrom = StartPerchSignature();
    }

    /// <summary>Every script object deployed (what already stands is kept) and wired.</summary>
    private void DeploySceneObjectsLive()
    {
        if (HeldByGenerateLock(DeployScriptsKind)) return;
        DeployAllSceneObjects();
        WireAllSceneObjects();
    }

    // ─────────────────────────────────────────────
    // THE ANGEL FOLLOWS HER START PERCH
    // ─────────────────────────────────────────────

    private string _angelPlacedFrom;   // null until the first look
    private double _angelNextCheckAt;

    /// <summary>The Start Here perch in the scene: which one, where, and its settings. "" when there is none.</summary>
    private static string StartPerchSignature()
    {
        // Found the way PlaceAngelOnStartPerch finds it, so it is the one she is stood on.
        var start = FindObjectsByType<AngelPerchPoint>()
            .FirstOrDefault(p => p.enabled && p.gameObject.activeInHierarchy && p.IsStartPerch);
        if (start == null) return "";
        var t = start.transform;
        return $"{start.name}|{t.position:F3}|{t.rotation.eulerAngles:F1}|{EditorJsonUtility.ToJson(start)}";
    }

    /// <summary>
    /// A few times a second: the angel stood on the Start Here perch again when it moved or
    /// another perch became it. The first look takes her as placed.
    /// </summary>
    private void CheckAngelStartPerch()
    {
        if (_data == null || EditorApplication.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < _angelNextCheckAt) return;
        _angelNextCheckAt = now + 0.5;
        if (IsSelectDragging || GUIUtility.hotControl != 0) return;   // once the drag is let go

        string sig = StartPerchSignature();
        if (_angelPlacedFrom == null) { _angelPlacedFrom = sig; return; }
        if (sig == _angelPlacedFrom) return;
        _angelPlacedFrom = sig;
        if (sig.Length == 0) return;   // no start perch: she is left where she is, as GENERATE leaves her

        if (HeldByGenerateLock(PlaceAngelKind)) return;
        Debug.Log("[LevelSelectDesigner] [LiveStartsDbg] start perch changed — standing the angel on it.");
        // Off the undo list: she just follows the perch, and an undo of the edit moves her back.
        PlaceAngelOnStartPerch(recordUndo: false);
    }
}

#endif
