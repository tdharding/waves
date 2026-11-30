using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The Occlusion toggle every placed piece of geometry carries — spikes, structures, outposts,
/// rim nodes, walkways, bridges, archways, pool towers, pipes and walls (rivers have their own
/// rule: the one the boat is on never fades).
///
/// Ticked, the piece gets an <see cref="OcclusionFade"/> and, where it has no collider of its
/// own, a camera-only collider under each of its meshes — so <see cref="CameraOccluderFader"/>
/// fades it when it blocks the view of the boat, even while the boat sails the river it stands
/// on. Walls and pipes collide already; for them the toggle only says whether they fade.
///
/// Rim nodes, walkways, bridges and archways are built as one mesh per run, which fades as a
/// whole — so the ticked ones are built as meshes of their own beside it instead
/// (<see cref="RefreshOcclusionPieces"/>), each fading on its own.
///
/// The toggle is a dropdown — Off, Whole Object, or Screen Circle, which fades only a soft circle
/// round the boat on screen (for big walls and set pieces). It is kept as the piece's
/// <c>occlusion</c> bool plus its <c>occlusionStyle</c>.
/// </summary>
public partial class LevelDesigner
{

    /// <summary>
    /// The pieces of a run's shared mesh that are ticked for Occlusion, each built as its own
    /// object under the run so it fades on its own. Every child starting with
    /// <paramref name="prefix"/> that is not in <paramref name="pieces"/> — unticked since, or
    /// gone — is taken away with its mesh asset.
    /// </summary>
    private void RefreshOcclusionPieces(RiverRunMesh record, string prefix,
                                        List<(string name, Mesh built, OcclusionStyle style)> pieces,
                                        Dictionary<string, UnityEngine.Object[]> presets = null)
    {
        var keep = new HashSet<string>();

        foreach (var (name, built, style) in pieces)
        {
            if (built == null || built.vertexCount == 0)
            {
                if (built != null) Object.DestroyImmediate(built);
                continue;
            }

            // Named for the Designer Overlay when the piece was built from a preset.
            var mesh = presets != null && presets.TryGetValue(name, out var from)
                     ? SaveGeneratedMesh(name, built, from)
                     : SaveGeneratedMesh(name, built);
            if (mesh == null) continue;
            keep.Add(name);

            GameObject go;
            var existing = record.transform.Find(name);
            if (existing != null)
            {
                go = existing.gameObject;
                var filter = go.GetComponent<MeshFilter>();
                if (filter == null) filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                EditorUtility.SetDirty(filter);

                var renderer = go.GetComponent<MeshRenderer>();
                if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _data.riverMaterial;
                EditorUtility.SetDirty(renderer);
            }
            else
            {
                go = NewMeshChild(record.gameObject, name, mesh);
            }

            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale    = Vector3.one;

            ApplyOcclusion(go, true, style);
        }

        for (int i = record.transform.childCount - 1; i >= 0; i--)
        {
            var child = record.transform.GetChild(i);
            if (!child.name.StartsWith(prefix) || keep.Contains(child.name)) continue;

            string asset = $"{GeneratedDir}/{child.name}.asset";
            Undo.DestroyObjectImmediate(child.gameObject);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(asset) != null) AssetDatabase.DeleteAsset(asset);
        }
    }

    /// <summary>The name a ticked piece of a run's shared mesh is built under.</summary>
    private static string OcclusionPieceName(string shared, string piece) =>
        $"{shared}{OcclusionPiecePrefix}{piece}";

    private const string OcclusionPiecePrefix = "_Occ_";
}

#endif
