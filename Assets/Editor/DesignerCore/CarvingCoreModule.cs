#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Carvings, core — what every element wearing carvings from the Wall Carving Library shares:
/// the library itself, the carving rows in a panel (Carving Name, Height, Offset Along, Scale,
/// Rotation, Strength — the element adds its own "which face" row), turning a carving into where
/// it sits in the world (<see cref="Place"/>), and handing carvings to a renderer's
/// <see cref="WallCarvings"/> component.
///
/// Each element keeps only its own placement: which face, and where its middle is. Today that is
/// walls (<c>WallCarvingCoreModule.cs</c>), river runs' outer walls and installation outposts; a
/// new element works out its centre and facing, calls <see cref="Place"/>, then
/// <see cref="HandOut"/>.
///
/// A static class rather than a part of DesignerCore, so windows outside the designers (the
/// Preset Editor) draw the same rows.
/// </summary>
public static class CarvingCore
{
    // ─────────────────────────────────────────────
    // LIBRARY
    // ─────────────────────────────────────────────

    private static WallCarvingLibrary s_library;

    /// <summary>The one Wall Carving Library — made in the WallCarvings folder when <paramref name="make"/> and there is none.</summary>
    public static WallCarvingLibrary Library(bool make)
    {
        if (s_library != null) return s_library;

        string guid = AssetDatabase.FindAssets("t:" + nameof(WallCarvingLibrary)).FirstOrDefault();
        if (guid != null)
            return s_library = AssetDatabase.LoadAssetAtPath<WallCarvingLibrary>(AssetDatabase.GUIDToAssetPath(guid));

        if (!make) return null;

        string folder = WallCarvingImport.Folder;
        if (!AssetDatabase.IsValidFolder(folder))
        {
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
        var library = ScriptableObject.CreateInstance<WallCarvingLibrary>();
        AssetDatabase.CreateAsset(library, folder + "/WallCarvingLibrary.asset");
        AssetDatabase.SaveAssets();
        return s_library = library;
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>The settings every carving has, whichever element it is on.</summary>
    public struct Rows
    {
        public string name;
        public float  height, offsetAlong, scale, rotation, strength;
    }

    /// <summary>
    /// A carving's rows: Carving Name (with the Library button), the element's own
    /// <paramref name="drawWhere"/> row (Side, Face…), Height, Offset Along, Scale, Rotation,
    /// Strength. Height and Offset Along are measured differently per element, so their tooltips
    /// are passed in. Values come back clamped as they are saved.
    /// </summary>
    public static void DrawRows(ref Rows v, WallCarvingLibrary library, Action drawWhere,
                                string heightTip, string alongTip)
    {
        v.name = NameRow(v.name, library);
        drawWhere?.Invoke();
        v.height = EditorGUILayout.FloatField(new GUIContent("Height", heightTip), v.height);
        v.offsetAlong = EditorGUILayout.FloatField(new GUIContent("Offset Along", alongTip), v.offsetAlong);
        v.scale = Mathf.Max(0.0001f, EditorGUILayout.FloatField(
            new GUIContent("Scale", "How wide the carving is. Its height follows from the picture's shape."),
            v.scale));
        v.rotation = EditorGUILayout.FloatField(
            new GUIContent("Rotation", "How far the carving is turned about its middle, in degrees: clockwise as " +
                                       "seen standing in front of the face, 0 upright."),
            v.rotation);
        v.strength = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Strength", "How deep the carving's relief looks: 0 flat, 1 as the picture is drawn, above 1 deeper."),
            v.strength));
    }

    /// <summary>The Carving Name popup from the library, and its Library button.</summary>
    public static string NameRow(string name, WallCarvingLibrary library)
    {
        var label = new GUIContent("Carving Name", "Which carving, by its name in the Wall Carving Library.");
        using (new EditorGUILayout.HorizontalScope())
        {
            string[] names = library != null ? library.Names() : new string[0];
            if (names.Length == 0)
            {
                EditorGUILayout.LabelField(label, new GUIContent(library == null ? "No Wall Carving Library yet"
                                                                                 : "Library is empty"), GUILayout.MinWidth(60f));
            }
            else
            {
                int at = Array.IndexOf(names, name);
                var shown = at < 0 && !string.IsNullOrEmpty(name)
                    ? names.Append($"{name} (not in library)").ToArray()
                    : names;
                int pick = EditorGUILayout.Popup(label,
                    at < 0 ? (string.IsNullOrEmpty(name) ? -1 : shown.Length - 1) : at, shown, GUILayout.MinWidth(60f));
                if (pick >= 0 && pick < names.Length) name = names[pick];
            }
            if (library != null &&
                GUILayout.Button(new GUIContent("Library", "Show the Wall Carving Library, to add carvings to it."),
                                 EditorStyles.miniButton, GUILayout.Width(52)))
            {
                Selection.activeObject = library;
                EditorGUIUtility.PingObject(library);
            }
        }
        return name ?? "";
    }

    // ─────────────────────────────────────────────
    // WHERE ONE SITS
    // ─────────────────────────────────────────────

    /// <summary>The picture's right, upright, as seen standing in front of a face looking out along <paramref name="facing"/>.</summary>
    public static Vector3 UprightRight(Vector3 facing) => Vector3.Cross(facing, Vector3.up).normalized;

    /// <summary>
    /// A carving placed on a face: its middle, the way the face looks out, and its settings. The
    /// picture's right starts upright and is turned by <paramref name="rotation"/> degrees about
    /// the facing — clockwise seen from in front (Unity turns clockwise looking back down the axis).
    /// </summary>
    public static WallCarvings.Placed Place(string name, Vector3 centre, Vector3 facing,
                                            float width, float depth, float strength, float rotation)
    {
        facing = facing.normalized;
        Vector3 right = UprightRight(facing);
        if (rotation != 0f) right = (Quaternion.AngleAxis(rotation, facing) * right).normalized;

        return new WallCarvings.Placed
        {
            carvingName = name,
            centre      = centre,
            right       = right,
            facing      = facing,
            width       = Mathf.Max(0.0001f, width),
            depth       = Mathf.Max(0.0001f, depth),
            strength    = Mathf.Max(0f, strength),
        };
    }

    /// <summary>The world box a carving covers — turned as it is — for finding the renderers it reaches onto.</summary>
    public static Bounds BoundsOf(WallCarvings.Placed placed, Texture2D map)
    {
        Vector3 facing = placed.facing.normalized;
        Vector3 right  = placed.right.normalized;
        float   height = map != null ? placed.width * map.height / Mathf.Max(1f, map.width) : placed.width;
        Vector3 half   = right * (placed.width * 0.5f);
        Vector3 up     = Vector3.Cross(right, facing).normalized * (height * 0.5f);   // the face's own up, as the shader reads it
        Vector3 deep   = facing * placed.depth;

        var box = new Bounds(placed.centre, Vector3.zero);
        foreach (var a in new[] { -1f, 1f })
        foreach (var b in new[] { -1f, 1f })
        foreach (var c in new[] { -1f, 1f })
            box.Encapsulate(placed.centre + half * a + up * b + deep * c);
        return box;
    }

    // ─────────────────────────────────────────────
    // HANDING THEM OUT
    // ─────────────────────────────────────────────

    /// <summary>
    /// Gives one renderer's object the carvings in <paramref name="placements"/> — the first
    /// <see cref="WallCarvings.MaxPerChunk"/>; <paramref name="dropped"/> says how many were left off.
    /// An object that never had carvings and gets none is left alone.
    /// </summary>
    public static void HandOut(GameObject go, List<WallCarvings.Placed> placements, bool undo, string undoName,
                               out int dropped)
    {
        dropped = 0;
        if (go == null || go.GetComponent<Renderer>() == null) return;

        placements ??= new List<WallCarvings.Placed>();
        dropped = Mathf.Max(0, placements.Count - WallCarvings.MaxPerChunk);
        if (dropped > 0) placements = placements.Take(WallCarvings.MaxPerChunk).ToList();

        SetOn(go, placements, undo, undoName);
    }

    /// <summary>Writes these carvings (already no more than a renderer can draw) onto the object's component.</summary>
    public static void SetOn(GameObject go, List<WallCarvings.Placed> on, bool undo, string undoName)
    {
        var existing = go.GetComponent<WallCarvings>();
        if (on.Count == 0 && existing == null) return;

        var carvings = existing;
        if (carvings == null)
            carvings = undo ? Undo.AddComponent<WallCarvings>(go) : go.AddComponent<WallCarvings>();
        else if (undo)
            Undo.RecordObject(carvings, undoName);

        carvings.library  = Library(make: on.Count > 0);
        carvings.carvings = on;
        EditorUtility.SetDirty(carvings);
        carvings.Apply();
    }
}

#endif
