using System.Collections.Generic;
using System.Linq;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Crossroads — a junction with a second branch leaving straight across from the first, so the
/// river running through is opened on both sides at once. Drawn by starting a river on a
/// junction that already has its branch; recorded as the junction's Mirror Branch.
///
///                    |  branch
///          ─────────(J)─────────    river running through
///                    |  mirror branch
///
/// Generate turns the mirror to leave exactly opposite the branch, whatever its drawn curve
/// does after its lead-in. That is what keeps the run whole: the two openings then share every
/// ring across the junction, and each takes its own half of the section, rim in to centreline.
/// So the mirror has to be the branch's own width — a different width puts its rings elsewhere.
/// Two branches at most.
/// </summary>
public partial class ExternalEnvironmentDesigner
{
    // A junction's branch or mirror, while that river still exists and starts on the junction.
    private LevelSelectDesignerData.DesignerPath BranchStartingAt(string nodeId, string pathId)
    {
        if (string.IsNullOrEmpty(pathId)) return null;
        var p = _data.paths.Find(x => x != null && x.pathId == pathId);
        return p != null && p.nodeIds.Count >= 2 && p.nodeIds[0] == nodeId ? p : null;
    }

    private LevelSelectDesignerData.DesignerPath MirrorBranchOf(LevelSelectDesignerData.DesignerJunction junc)
        => junc == null ? null : BranchStartingAt(junc.nodeId, junc.mirrorBranchPathId);

    private LevelSelectDesignerData.DesignerPath FirstBranchOf(LevelSelectDesignerData.DesignerJunction junc)
        => junc == null ? null : BranchStartingAt(junc.nodeId, junc.branchPathId);

    /// <summary>
    /// Why <paramref name="path"/> can't be this junction's mirror branch, or null when it can.
    /// Width is not checked here — a river just drawn has no Run Shape of its own yet; Generate
    /// says so if the two differ.
    /// </summary>
    private string WhyCannotBeMirrorBranch(LevelSelectDesignerData.DesignerJunction junc,
                                           LevelSelectDesignerData.DesignerPath path)
    {
        if (junc == null || path == null)            return "missing";
        if (path.nodeIds.Count < 2 || path.nodeIds[0] != junc.nodeId)
                                                     return "it doesn't start at the junction";
        if (path.pathId == junc.riverPathId)         return "it's the river running through";
        if (FirstBranchOf(junc) == null)             return "the junction has no branch yet";
        if (path.pathId == junc.branchPathId)        return "it's already the branch";

        var mirror = MirrorBranchOf(junc);
        if (mirror != null && mirror != path)        return "the junction already has two branches";
        return null;
    }

    /// <summary>True when a river drawn out of this junction node would be one too many.</summary>
    private bool JunctionIsFull(string nodeId)
    {
        var junc = _data.junctions.Find(j => j != null && j.nodeId == nodeId);
        return junc != null && FirstBranchOf(junc) != null && MirrorBranchOf(junc) != null;
    }

    /// <summary>
    /// Why the mirror can't be built opposite the branch it mirrors, or null when it can. Both
    /// openings land on the same rings of the river running through only when the two sections
    /// have the very same lines across them.
    /// </summary>
    private string MirrorWidthMismatch(LevelSelectDesignerData.DesignerPath branch,
                                       LevelSelectDesignerData.DesignerPath mirror)
    {
        if (branch == null || mirror == null) return null;

        var a = RiverMeshBuilder.TopColumns(RunProfileForRiver(branch.riverName), MeshEdge);
        var b = RiverMeshBuilder.TopColumns(RunProfileForRiver(mirror.riverName), MeshEdge);

        bool same = a.Count == b.Count;
        for (int i = 0; same && i < a.Count; i++)
            same = Mathf.Abs(a[i] - b[i]) < 0.0001f;

        return same ? null
                    : $"'{PathDisplayName(mirror)}' isn't the same width as '{PathDisplayName(branch)}' — " +
                      "give it the same Run Shape";
    }

    /// <summary>
    /// The rivers leaving a junction, branch first. The branch is the junction's own when it
    /// names one; otherwise the first other river with the node in it, as Generate has always
    /// read it. The mirror comes second, only when both are there.
    /// </summary>
    private List<LevelSelectDesignerData.DesignerPath> JunctionBranchesFor(
        LevelSelectDesignerData.DesignerJunction junc, string throughSourcePathId)
    {
        var list = new List<LevelSelectDesignerData.DesignerPath>();

        var mirror = MirrorBranchOf(junc);
        var branch = FirstBranchOf(junc);
        if (branch != null && branch.pathId == throughSourcePathId) branch = null;
        if (mirror != null && mirror.pathId == throughSourcePathId) mirror = null;

        branch ??= _data.paths.FirstOrDefault(p => p.pathId != throughSourcePathId &&
                                                   p != mirror &&
                                                   p.nodeIds.Contains(junc.nodeId));
        list.Add(branch);
        if (branch != null && mirror != null && mirror != branch) list.Add(mirror);
        return list;
    }

    // The keys Generate files a branch's start under — one per branch, so a crossroads' two
    // branches each keep their own heading, collar and water.
    private static string BranchKey(string nodeId, string branchSourcePathId)
        => nodeId + "|" + (branchSourcePathId ?? "");

    private string BranchKeyOf(LevelSelectDesignerData.DesignerPath path)
        => path == null || path.nodeIds.Count == 0 ? "" : BranchKey(path.nodeIds[0], SourcePathId(path));

    /// <summary>
    /// A river just drawn out of a junction node: the branch if the junction has none, the
    /// mirror if it has. Says why when it can be neither.
    /// </summary>
    private void RecordBranchDrawnFrom(LevelSelectDesignerData.DesignerJunction junc,
                                       LevelSelectDesignerData.DesignerPath path)
    {
        if (junc == null || path == null) return;

        if (FirstBranchOf(junc) == null || junc.branchPathId == path.pathId)
            junc.branchPathId = path.pathId;
        else
        {
            string why = WhyCannotBeMirrorBranch(junc, path);
            if (why != null)
            {
                _consoleStatusMsg = $"'{PathDisplayName(path)}' isn't on the junction: {why}.";
                Debug.LogWarning($"[LevelSelectDesigner] {_consoleStatusMsg}");
                return;
            }
            junc.mirrorBranchPathId = path.pathId;
            _consoleStatusMsg = $"Crossroads: '{PathDisplayName(path)}' leaves opposite " +
                                $"'{PathDisplayName(FirstBranchOf(junc))}'.";
            Debug.Log($"[LevelSelectDesigner] {_consoleStatusMsg} Generate to rebuild the runs.");
        }

        if (!junc.pathIds.Contains(path.pathId)) junc.pathIds.Add(path.pathId);
        RefreshJunctionLeadIns(junc);
    }

    /// <summary>
    /// Repair: a junction with no mirror but a second river starting on it takes that river as
    /// its mirror — which is what a river drawn out of a junction before crossroads existed
    /// was meant to be.
    /// </summary>
    private void RepairMirrorBranch(LevelSelectDesignerData.DesignerJunction junc)
    {
        if (!string.IsNullOrEmpty(junc.mirrorBranchPathId) && MirrorBranchOf(junc) == null)
            junc.mirrorBranchPathId = null;

        var starting = _data.paths.Where(p => p != null && p.nodeIds.Count >= 2 &&
                                              p.nodeIds[0] == junc.nodeId &&
                                              p.pathId != junc.riverPathId).ToList();

        if (FirstBranchOf(junc) == null && starting.Count > 0)
            junc.branchPathId = starting[0].pathId;

        if (MirrorBranchOf(junc) == null)
        {
            var second = starting.FirstOrDefault(p => p.pathId != junc.branchPathId);
            if (second != null && WhyCannotBeMirrorBranch(junc, second) == null)
                junc.mirrorBranchPathId = second.pathId;
        }
    }
}

#endif
