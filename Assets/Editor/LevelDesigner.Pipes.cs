using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Pipes: hollow pipes standing over the map on support stems, with a ring round the pipe at
/// every support.
///
/// The pipe tool itself — map, panel, Pipe Select and building — is the designers' shared one
/// (DesignerCore/PipeCoreModule.cs), so the Interior Designer's pipes are the same tool.
/// This file is what Level Select gives it: its pipes, where they're parented (PIPES), Pipe mode,
/// and its soul juice tanks — a hub's ring stands out on its linked tank's side, a tank's Intake
/// Hub is picked from the hubs near it, and the intakes are laid again whenever a pipe changes.
/// </summary>
public partial class LevelDesigner
{
    private const string PipesParent = "PIPES";

    // ─────────────────────────────────────────────
    // FOR THE SHARED PIPE TOOL
    // ─────────────────────────────────────────────

    protected override List<LevelSelectDesignerData.DesignerPipe> DesignerPipes => _data?.pipes;

    protected override GameObject FindPipesParent() => GameObject.Find(PipesParent);

    protected override void UsePipeTool() => SetMode(DesignerMode.Pipe);

    protected override bool PipePanelShown => _mode == DesignerMode.Pipe || _mode == DesignerMode.Select;

    // A pipe's Height counts up from the ground under each node, and its stems stand on the ground
    // under them — the landscape (an island's ground, a lake's bed), as the structures stand on it.
    protected override float PipeGroundWorldY(Vector2 xz) => StructureGroundY(xz);

    protected override float PipeStemFootY(Vector2 xz) => PipeGround(xz) - WallRimTopY;

    protected override bool PipeHubTankTop(string hubId, out Vector3 top)
    {
        top = default;
        var pool = TankLinkedTo(hubId);
        return pool != null && TankTopHubWorld(pool, out top);
    }

    protected override void DrawPipeHubNote(LevelSelectDesignerData.PipeNode node)
    {
        var linked = TankLinkedTo(node.hubId);
        EditorGUILayout.LabelField(linked != null ? $"Feeds the soul juice tank on {linked.nodeId}."
                                                  : "No soul juice tank linked — pick it from a tank's Intake Hub.",
                                   EditorStyles.wordWrappedMiniLabel);
    }

    // A tank's intake reaches a pipe's hub, so it is laid again whenever a pipe is built or goes.
    protected override void AfterPipesChanged() => RebuildTankIntakes();

    // ─────────────────────────────────────────────
    // SOUL JUICE TANKS
    // ─────────────────────────────────────────────

    /// <summary>The pool whose soul juice tank takes its intake from <paramref name="hubId"/>, or null.</summary>
    private LevelSelectDesignerData.DesignerPool TankLinkedTo(string hubId)
        => string.IsNullOrEmpty(hubId) ? null
         : _data.pools.Find(p => p != null && p.tankHubId == hubId && p.hasTower &&
                                 p.towerKind == LevelSelectDesignerData.TowerKind.SoulJuiceTank);

    /// <summary>
    /// Where the middle of a soul juice tank's top hub face is in the world: off the tank as
    /// generated, or off its pool's node when it isn't built yet.
    /// </summary>
    private bool TankTopHubWorld(LevelSelectDesignerData.DesignerPool pool, out Vector3 top)
    {
        top = default;
        if (pool?.soulJuiceTank == null) return false;
        var placed = pool.soulJuiceTank.Scaled(pool.towerScale);

        var tank = FindGeneratedPoolTower(pool);
        if (tank != null) { top = tank.TransformPoint(placed.TopHubFace); return true; }

        var node = _data.nodes.Find(n => n.id == pool.nodeId);
        if (node == null) return false;
        top = node.worldPosition + placed.TopHubFace;
        return true;
    }

    /// <summary>
    /// The Intake Hub dropdown for a soul juice tank: None, then every pipe hub within the Hub
    /// Reach set under Pipes in Level Select Settings, nearest first. A hub already feeding
    /// another tank isn't offered. Hands back the hub id picked.
    /// </summary>
    private string DrawTankIntakeHubField(LevelSelectDesignerData.DesignerPool pool)
    {
        var node = _data.nodes.Find(n => n.id == pool.nodeId);
        Vector2 at = node != null ? new Vector2(node.worldPosition.x, node.worldPosition.z) : Vector2.zero;
        float reach = LevelSelectDesignerSettings.PipeHubReach;

        var near = new List<(string id, string label, float dist)>();
        for (int p = 0; p < _data.pipes.Count; p++)
        {
            var pipe = _data.pipes[p];
            if (pipe?.nodes == null) continue;
            for (int i = 0; i < pipe.nodes.Count; i++)
            {
                var n = pipe.nodes[i];
                if (n == null || !n.hub || string.IsNullOrEmpty(n.hubId)) continue;

                var other = TankLinkedTo(n.hubId);
                if (other != null && other != pool) continue;

                float dist = Vector2.Distance(at, n.positionXZ);
                if (dist > reach && n.hubId != pool.tankHubId) continue;
                near.Add((n.hubId, $"Pipe {p + 1} · Node {i + 1}  ({dist:F2} m)", dist));
            }
        }
        near.Sort((a, b) => a.dist.CompareTo(b.dist));

        var labels = new List<GUIContent> { new GUIContent("None") };
        labels.AddRange(near.Select(h => new GUIContent(h.label)));
        int index = Mathf.Max(0, near.FindIndex(h => h.id == pool.tankHubId) + 1);


        index = EditorGUILayout.Popup(
            new GUIContent("Intake Hub", "The pipe hub the intake runs up to — hubs within Hub Reach (Level " +
                                         "Select Settings > Pipes), nearest first. A hub feeds one tank only."),
            index, labels.ToArray());
        if (near.Count == 0)
            EditorGUILayout.LabelField($"No free pipe hub within {reach:F1} m.", EditorStyles.miniLabel);

        return index <= 0 ? null : near[index - 1].id;
    }
}

#endif
