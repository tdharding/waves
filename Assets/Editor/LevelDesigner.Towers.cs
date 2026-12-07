using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Lollipop towers — a cylinder stem with an orb on top. Every installation outpost carries one
/// (built into the outpost's own mesh, see the Outposts partial); a pool can stand one in the
/// middle of its island, which is what this file builds.
///
/// A pool tower is its own object under the pool, in the river material, with its base on the
/// island top — flush with the rim, so at the pool's own origin. It is only built while the
/// island's radius is above <see cref="LevelSelectDesignerData.PoolTowerMinIsland"/>.
/// </summary>
public partial class LevelDesigner
{
    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────


    // ─────────────────────────────────────────────
    // PRESET EDITS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A preset was just edited in the preset editor: everything placed that uses it takes its
    /// settings again, and rebuilds after the usual tower pause — in the preset edit's own undo
    /// step. What stays with each placement (where it stands, Placement Scale, perch) is untouched.
    /// </summary>
    private void OnPresetEdited(ScriptableObject preset)
    {
        if (_data == null || preset == null) return;

        // The boat is built from its preset by its own model — nothing on the map wears one.
        if (OnBoatDesignPresetEdited(preset)) return;

        // Nothing is built from a Ripple Area Preset: the water reads it live (RippleAreas.cs).
        // Only the map's crests need redrawing.
        if (preset is RippleAreaPreset) { Repaint(); return; }

        // Nor from a Lighting Zone Preset: the zones read it every frame (LightingZones.cs).
        if (preset is LightingZonePreset) { Repaint(); return; }

        // Nor from a Porthole Light Ray Preset: each beam reads it every frame (PortholeLightRay.cs).
        if (preset is PortholeLightRayPreset) { Repaint(); return; }

        Undo.RecordObject(_data, "Edit Preset");
        var rebuilds = new System.Collections.Generic.Dictionary<object, System.Action>();

        // Outposts on the river: the outpost itself, and its Left bank when Side is Both.
        foreach (var outpost in _data.outposts)
        {
            if (outpost == null) continue;
            var o = outpost;
            if (TakePreset(o, preset) | TakePreset(o.bothLeft, preset)
                | HoldsInner(o.tower, preset) | HoldsInner(o.bothLeft?.tower, preset))
                rebuilds[o] = () => RebuildOutpost(o);
        }

        foreach (var structure in _data.structures)
        {
            if (structure == null) continue;
            var s = structure;
            bool changed = TakePreset(s.outpost, preset);
            if (changed) SyncStructureOutpost(s);
            if (preset is LollipopTowerPreset sl && s.towerPreset  == sl) { s.tower  = sl.Build(); changed = true; }
            if (preset is TurretTowerPreset   st && s.turretPreset == st) { s.turret = st.Build(); changed = true; }
            if (HoldsInner(s.tower, preset) || HoldsInner(s.outpost?.tower, preset)) changed = true;
            // Wearing a structure preset: taken whole again, so an island point's Scale stays on its outpost too.
            if (changed && s.structurePreset != null)
                TakeStructureSettings(s, s.structurePreset.Build(), StructurePresetScale(s));
            if (changed) rebuilds[s] = () => RebuildStructure(s);
        }

        foreach (var pool in _data.pools)
        {
            if (pool == null) continue;
            var p = pool;
            bool changed = false;
            if (preset is LollipopTowerPreset  pl && p.towerPreset     == pl) { p.tower     = pl.Build(); changed = true; }
            if (preset is TurretTowerPreset    pt && p.turretPreset    == pt) { p.turret    = pt.Build(); changed = true; }
            if (preset is SoulJuiceTankPreset ps && p.soulJuiceTankPreset == ps) { p.soulJuiceTank = ps.Build(); changed = true; }
            if (preset is SoulFishBowlPreset  pf && p.soulFishBowlPreset  == pf) { p.soulFishBowl  = pf.Build(); changed = true; }
            if (preset is NomKabarTreePreset   pn && p.nomKabarTreePreset == pn) { p.nomKabarTree = pn.Build(); changed = true; }
            if (HoldsInner(p.tower, preset)) changed = true;
            if (changed) rebuilds[p] = () => RebuildPoolTower(p);
        }

        foreach (var arena in _data.arenas)
        {
            if (arena == null) continue;
            var a = arena;
            bool changed = false;
            if (preset is LollipopTowerPreset al && a.centreTowerPreset == al) { a.centreTower = al.Build(); changed = true; }
            if (HoldsInner(a.centreTower, preset)) changed = true;
            if (changed) rebuilds[a] = () => RebuildArenaCentreTower(a);
        }

        TakeNomKabarTreePreset(preset as NomKabarTreePreset, rebuilds);
        TakeBlobStructurePreset(preset as BlobStructurePreset, rebuilds);
        TakeFreestandingStructurePreset(preset as FreestandingStructurePreset, rebuilds);
        TakeLakeIslandPreset(preset as LakeIslandPreset, rebuilds);
        TakeStructureSpherePreset(preset, rebuilds);

        // Walls: the designers' shared wall tool (DesignerCore/WallCoreModule.cs).
        TakeWallPresets(preset, rebuilds);
        TakePipePresets(preset, rebuilds);   // DesignerCore/PipeCoreModule.cs

        foreach (var rim in _data.rimNodes)
        {
            if (rim == null) continue;
            bool changed = false;
            if (preset is LollipopTowerPreset rl)
            {
                if (rim.towerPreset == rl)                                  { rim.tower = rl.Build();          changed = true; }
                if (rim.bothLeft != null && rim.bothLeft.towerPreset == rl) { rim.bothLeft.tower = rl.Build(); changed = true; }
            }
            if (preset is TurretTowerPreset rt)
            {
                if (rim.turretPreset == rt)                                   { rim.turret = rt.Build();          changed = true; }
                if (rim.bothLeft != null && rim.bothLeft.turretPreset == rt) { rim.bothLeft.turret = rt.Build(); changed = true; }
            }
            if (HoldsInner(rim.tower, preset) || HoldsInner(rim.bothLeft?.tower, preset)) changed = true;
            string nodeId = rim.nodeId;
            if (changed) rebuilds["RimNode:" + nodeId] = () => RebuildRimNodesAt(nodeId);
        }

        if (preset is BridgePreset bp && _data.bridges != null)
            foreach (var bridge in _data.bridges)
            {
                if (bridge == null || bridge.bridgePreset != bp) continue;
                bp.Build().ApplyTo(bridge);
                var path = _data.paths.Find(p => p.nodeIds.Contains(bridge.nodeId));
                if (path == null) continue;
                string pathId = path.pathId;
                rebuilds["Bridge:" + pathId] = () => RebuildWalkwaysOnPath(pathId, false);
            }

        if (preset is ArchwayPreset ap && _data.archways != null)
            foreach (var archway in _data.archways)
            {
                if (archway == null || archway.archwayPreset != ap) continue;
                ap.Build().ApplyTo(archway);
                string pathId = archway.pathId;
                rebuilds["Archway:" + pathId] = () => RebuildWalkwaysOnPath(pathId, false);
            }

        // Rim walls (river nodes and pools) wearing a Rim Wall preset.
        TakeRimWallPreset(preset as RimWallPreset, rebuilds);

        // Rim nodes wearing a Rim Node preset, and arena doors wearing a door preset.
        TakeRimNodePreset(preset as RimNodePreset, rebuilds);
        TakeArenaDoorPreset(preset as ArenaDoorPreset, rebuilds);

        RunPresetRebuilds(rebuilds);   // past the designer's lock: the Preset Editor has its own
    }

    /// <summary>
    /// Every lollipop orb built from <paramref name="preset"/> in the open scene: the object it is
    /// on, its tower's base in that object's frame, and the Placement Scale it was built at.
    /// </summary>
    internal static System.Collections.Generic.List<(Transform frame, Vector3 basePos, float scale)>
        PlacedLollipopsUsing(LollipopTowerPreset preset)
    {
        var placed = new System.Collections.Generic.List<(Transform, Vector3, float)>();
        if (preset == null) return placed;

        foreach (var mark in FindObjectsByType<LollipopHoleHandles>(FindObjectsInactive.Exclude))
        {
            if (mark == null || mark.preset != preset || mark.bases == null) continue;
            foreach (var basePos in mark.bases) placed.Add((mark.transform, basePos, mark.scale));
        }
        return placed;
    }

    /// <summary>
    /// Puts <paramref name="preset"/> back on one outpost's settings when they use it — the whole
    /// outpost preset, or just its lollipop or turret. True when anything changed.
    /// </summary>
    private static bool TakePreset(LevelSelectDesignerData.DesignerOutpost o, ScriptableObject preset)
    {
        if (o == null) return false;

        switch (preset)
        {
            case InstallationOutpostPreset op when o.preset == op:
                op.ApplyTo(o);
                return true;
            case LollipopTowerPreset lp when o.towerPreset == lp:
                o.tower = lp.Build();
                return true;
            case TurretTowerPreset tp when o.turretPreset == tp:
                o.turret = tp.Build();
                return true;
        }
        return false;
    }

    /// <summary>
    /// Stem and orb fields for a tower. Hands back an edited copy, so the caller writes it only
    /// inside its own change check. A turret's body leaves out Destruction — its head is its own.
    /// <paramref name="withOrbShapes"/> false leaves out the Orb Seat, Orb Shape and Top Lollipop,
    /// which only a lollipop has — not a turret's body or a soul juice tank.
    /// <paramref name="onInnerPresetCreated"/> is handed the preset the Inner Lollipop row's New
    /// makes, after this GUI pass, to put on the tower itself — <paramref name="onTopPresetCreated"/>
    /// the same for the Top Lollipop row. <paramref name="context"/> tells one tower's hole dropdowns
    /// from another's.
    /// </summary>
    internal static LollipopTower DrawLollipopTowerFields(LollipopTower tower, bool withDestruction = true,
                                                          System.Action<LollipopTowerPreset> onInnerPresetCreated = null,
                                                          string context = null, bool withOrbShapes = true,
                                                          System.Action<LollipopTowerPreset> onTopPresetCreated = null)
    {
        var edited = (tower ?? new LollipopTower()).Clone();
        EditorGUI.BeginChangeCheck();

        edited.stemRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Stem Radius", "Radius of the cylinder stem."), edited.stemRadius));
        edited.stemHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Stem Height", "Height of the stem, from its base up to where it meets the orb."),
            edited.stemHeight));
        if (withOrbShapes)
        {
            edited.orbSeatHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Orb Seat Height", "Height of the orb seat — a cone on top of the stem, from the " +
                                                  "stem's radius out to the orb seat radius, that the orb sits in. " +
                                                  "0 = no orb seat."),
                edited.orbSeatHeight));
            using (new EditorGUI.DisabledScope(edited.orbSeatHeight <= 0f))
                edited.orbSeatRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                    new GUIContent("Orb Seat Radius", "Radius of the orb seat's top, where the orb sits in it."),
                    edited.orbSeatRadius));
        }
        edited.orbRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Orb Radius", "Radius of the orb on top — the doughnut's outside, when it is a doughnut."),
            edited.orbRadius));
        if (withOrbShapes)
        {
            edited.orbShape = (LollipopTower.OrbShape)EditorGUILayout.EnumPopup(
                new GUIContent("Orb Shape", "The shape on top: a sphere, or a doughnut standing upright like a " +
                                            "wheel, its hole looking forward. Destruction is for the sphere only."),
                edited.orbShape);
            using (new EditorGUI.DisabledScope(edited.orbShape != LollipopTower.OrbShape.Doughnut))
            {
                edited.doughnutThickness = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                    new GUIContent("Doughnut Thickness", "How thick the doughnut's ring is, from its outside in to " +
                                                         "its hole. Up to Orb Radius, where the hole closes."),
                    edited.doughnutThickness));
                edited.doughnutHoleScale = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent("Hole Scale", "The hole's size, as a share of what Doughnut Thickness leaves. " +
                                                 "1 = as Thickness leaves it; bigger opens it (the ring goes thinner " +
                                                 "round it, its outside and depth stay); 0 closes it."),
                    edited.doughnutHoleScale));
                edited.doughnutHoleAngle = EditorGUILayout.FloatField(
                    new GUIContent("Hole Angle", "Which way the hole faces, in degrees round the upright. " +
                                                 "0 = looking forward."),
                    edited.doughnutHoleAngle);
            }
        }
        edited.lowerRampHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Lower Ramp Height", "Height of the lower ramp under the base, flaring out from the base " +
                                                "radius to the lower ramp radius on the ground. 0 = no lower ramp."),
            edited.lowerRampHeight));
        edited.lowerRampRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Lower Ramp Radius", "Radius of the lower ramp's foot on the ground — the radius it " +
                                                "flares out to from the base."),
            edited.lowerRampRadius));
        edited.baseRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Base Radius", "Radius of the round base the stem stands on."), edited.baseRadius));
        edited.baseHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Base Height", "Height of the round base. 0 = no base, and the stem stands on the ground."),
            edited.baseHeight));
        edited.rampHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Upper Ramp Height", "Height of the upper ramp on top of the base, sloping in from the " +
                                                "base radius to the base 2 radius. 0 = no upper ramp."),
            edited.rampHeight));
        edited.base2Radius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Base 2 Radius", "Radius of the second base on top of the upper ramp — and the radius " +
                                            "the upper ramp slopes in to."),
            edited.base2Radius));
        edited.base2Height = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Base 2 Height", "Height of the second base, on top of the upper ramp. 0 = no second base."),
            edited.base2Height));

        if (withOrbShapes) DrawTopLollipopFields(edited, tower, onTopPresetCreated);
        if (withOrbShapes) DrawPipeConnectorFields(edited, context ?? "Lollipop");

        if (withDestruction)
        {
            EditorGUILayout.Space(4);
            using (new EditorGUI.DisabledScope(edited.orbShape == LollipopTower.OrbShape.Doughnut))
            {
                edited.destruction = EditorGUILayout.Toggle(
                    new GUIContent("Destruction", "Breaks holes into the orb. The orb becomes a hollow shell, " +
                                                  "seen inside through the holes. Sphere only — greyed for a doughnut."),
                    edited.destruction);
                using (new EditorGUI.DisabledScope(!edited.destruction))
                {
                    EditorGUI.indentLevel++;
                    DrawOrbDamageFields(edited, tower, context ?? "Lollipop", onInnerPresetCreated);
                    EditorGUI.indentLevel--;
                }
            }
        }

        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    /// <summary>
    /// The Top Lollipop tick and, when on, its preset, Top Lollipop Scale and cap, on
    /// <paramref name="edited"/>. Picking a preset fills in a Scale that suits the orb, which can
    /// then be edited like any other field. <paramref name="source"/> is the tower as it was, which a
    /// New top lollipop preset is made from.
    /// </summary>
    private static void DrawTopLollipopFields(LollipopTower edited, LollipopTower source,
                                              System.Action<LollipopTowerPreset> onTopPresetCreated)
    {
        EditorGUILayout.Space(4);
        edited.topLollipop = EditorGUILayout.Toggle(
            new GUIContent("Top Lollipop", "Stands a small lollipop on top of the orb, on its cap."),
            edited.topLollipop);
        if (!edited.topLollipop) return;

        EditorGUI.indentLevel++;
        var picked = LevelSelectPresetEditorWindow.DrawPresetLink(
            new GUIContent("Top Lollipop Preset", "The lollipop tower preset the top lollipop is built from. " +
                                                  "Built whole — its own Destruction, Inner Lollipop and Top " +
                                                  "Lollipop are left off."),
            edited.topLollipopPreset, LollipopPresetFolder, "Lollipop Tower",
            () =>
            {
                // From the top lollipop already chosen, or else this tower, whole.
                var made = CreateInstance<LollipopTowerPreset>();
                var from = source?.topLollipopPreset != null ? source.topLollipopPreset.Build()
                                                             : (source ?? new LollipopTower()).Clone();
                from.destruction   = false;
                from.innerLollipop = false;
                from.topLollipop   = false;
                made.CopyFrom(from);
                return made;
            },
            made => onTopPresetCreated?.Invoke(made));
        if (picked != edited.topLollipopPreset)
        {
            edited.topLollipopPreset = picked;
            if (picked != null) edited.topLollipopScale = edited.TopLollipopFitScale(picked);
        }
        edited.topLollipopScale = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Top Lollipop Scale", "The top lollipop's size, as a share of its preset's. Filled in " +
                                                 "to suit the orb when a preset is picked — it then stands as " +
                                                 "tall as the orb's radius."),
            edited.topLollipopScale));

        edited.capHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Cap Height", "Height of the cap — a cone on top of the orb, from the cap radius on " +
                                         "the orb in to the cap top radius, that the top lollipop stands on. " +
                                         "0 = no cap, and the top lollipop stands on the orb."),
            edited.capHeight));
        using (new EditorGUI.DisabledScope(edited.capHeight <= 0f))
        {
            edited.capRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                new GUIContent("Cap Radius", "Radius of the cap's foot, where it sits on the orb."),
                edited.capRadius));
            edited.capTopRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                new GUIContent("Cap Top Radius", "Radius of the cap's flat top, where the top lollipop stands."),
                edited.capTopRadius));
        }
        EditorGUI.indentLevel--;
    }

    /// <summary>
    /// The broken orb's own fields on <paramref name="edited"/> — its holes, shell thickness and
    /// inner lollipop — without the Destruction tick that turns them on. <paramref name="source"/>
    /// is the tower as it was, which a New inner lollipop preset is made from.
    /// </summary>
    private static void DrawOrbDamageFields(LollipopTower edited, LollipopTower source, string context,
                                            System.Action<LollipopTowerPreset> onInnerPresetCreated)
    {
        DrawOrbHoles(edited, context);
        edited.holeEdgeThickness = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Hole Edge Thickness", "How thick the orb's shell is — the band you see " +
                                                  "round the hole's edge."),
            edited.holeEdgeThickness));

        EditorGUILayout.Space(2);
        edited.innerLollipop = EditorGUILayout.Toggle(
            new GUIContent("Inner Lollipop", "Stands a small lollipop inside the broken orb, on the " +
                                             "lowest point of its floor."),
            edited.innerLollipop);
        if (edited.innerLollipop)
        {
            EditorGUI.indentLevel++;
            edited.innerLollipopPreset = LevelSelectPresetEditorWindow.DrawPresetLink(
                new GUIContent("Inner Lollipop Preset", "The lollipop tower preset the inner lollipop is " +
                                                        "built from. Always built whole — its own " +
                                                        "Destruction and Inner Lollipop are ignored."),
                edited.innerLollipopPreset, LollipopPresetFolder, "Lollipop Tower",
                () =>
                {
                    // From the inner lollipop already chosen, or else this tower, whole.
                    var made = CreateInstance<LollipopTowerPreset>();
                    var from = source?.innerLollipopPreset != null ? source.innerLollipopPreset.Build()
                                                                   : (source ?? new LollipopTower()).Clone();
                    from.destruction   = false;
                    from.innerLollipop = false;
                    made.CopyFrom(from);
                    return made;
                },
                made => onInnerPresetCreated?.Invoke(made));
            edited.innerLollipopSize = EditorGUILayout.Slider(
                new GUIContent("Inner Lollipop Size", "How tall the inner lollipop stands, as a share of " +
                                                      "the space inside the orb above where it stands. " +
                                                      "1 = its orb touches the top of the hollow."),
                edited.innerLollipopSize, 0.05f, 1f);
            EditorGUI.indentLevel--;
        }
    }

    private static readonly System.Collections.Generic.HashSet<string> s_openOrbHoles =
        new System.Collections.Generic.HashSet<string>();

    /// <summary>
    /// The orb's Holes list, each hole in a dropdown of its own, on <paramref name="edited"/>. A
    /// tower made before the list has its single hole moved in as Hole 1 first.
    /// </summary>
    private static void DrawOrbHoles(LollipopTower edited, string context)
    {
        edited.ListHoles();

        EditorGUILayout.LabelField("Holes", EditorStyles.miniBoldLabel);
        int remove = -1;
        for (int i = 0; i < edited.holes.Count; i++)
        {
            var    hole = edited.holes[i];
            string key  = $"{context}:{i}";
            bool   open = s_openOrbHoles.Contains(key);
            if (hole == null) continue;

            bool now;
            using (new EditorGUILayout.HorizontalScope())
            {
                // Opening a dropdown is not an edit, so it never counts as a change.
                bool changed = GUI.changed;
                now = EditorGUILayout.Foldout(open, $"Hole {i + 1}", true);
                GUI.changed = changed;
                if (GUILayout.Button(new GUIContent("×", "Remove this hole."), EditorStyles.miniButton,
                                     GUILayout.Width(22f)))
                    remove = i;
            }
            if (now != open)
            {
                if (now) s_openOrbHoles.Add(key); else s_openOrbHoles.Remove(key);
            }
            if (!now) continue;

            EditorGUI.indentLevel++;
            hole.around = EditorGUILayout.Slider(
                new GUIContent("Around", "Where the hole sits round the orb, in degrees."),
                hole.around, -180f, 180f);
            hole.upDown = EditorGUILayout.Slider(
                new GUIContent("Up/Down", "How far the hole sits above (+) or below (−) the orb's middle, in " +
                                          "degrees. 90 = right on top."),
                hole.upDown, -90f, 90f);
            hole.size = EditorGUILayout.Slider(
                new GUIContent("Size", "How big the hole is: degrees from its middle out to its edge, before " +
                                       "the edge's rounded shapes."),
                hole.size, 1f, 150f);
            hole.edgeComplexity = EditorGUILayout.IntSlider(
                new GUIContent("Edge Complexity", "How many rounded shapes run round the hole's edge. 0 = a " +
                                                  "plain round hole."),
                hole.edgeComplexity, 0, 16);
            hole.edgeDepth = EditorGUILayout.Slider(
                new GUIContent("Edge Depth", "How far the edge's rounded shapes reach out past the hole, as a " +
                                             "share of Size."),
                hole.edgeDepth, 0f, 1f);
            hole.edgeUnevenness = EditorGUILayout.Slider(
                new GUIContent("Edge Unevenness", "How much the edge's rounded shapes differ from each other in " +
                                                  "length, width and spacing. 0 = all alike."),
                hole.edgeUnevenness, 0f, 1f);
            hole.edgeRoundness = EditorGUILayout.Slider(
                new GUIContent("Edge Roundness", "The shape of each rounded shape on the edge: low = broad gentle " +
                                                 "waves, high = full rounded tips."),
                hole.edgeRoundness, 0f, 1f);
            EditorGUI.indentLevel--;
        }

        if (remove >= 0)
        {
            edited.holes.RemoveAt(remove);
            GUI.changed = true;
        }

        if (GUILayout.Button(new GUIContent("Add Hole", "A hole a third of the way round the orb from the last one. " +
                                                        "Holes that overlap join into one."),
                             EditorStyles.miniButton))
        {
            var   last   = edited.holes.Count > 0 ? edited.holes[edited.holes.Count - 1] : null;
            float around = last != null ? Mathf.Repeat(last.around + 120f + 180f, 360f) - 180f : 0f;
            edited.holes.Add(new LollipopTower.Hole { around = around });
            s_openOrbHoles.Add($"{context}:{edited.holes.Count - 1}");
            GUI.changed = true;
        }
    }

    private static readonly System.Collections.Generic.HashSet<string> s_openPipeConnectors =
        new System.Collections.Generic.HashSet<string>();

    /// <summary>
    /// The lollipop's Pipe Connectors on <paramref name="edited"/>, each in a fold out of its own:
    /// a sleeve round the stem and a socket standing out of it, that a pipe's end node can be
    /// linked into from the Pipe panel. No clamps — sizes are the user's own.
    /// </summary>
    private static void DrawPipeConnectorFields(LollipopTower edited, string context)
    {
        edited.pipeConnectors ??= new System.Collections.Generic.List<LollipopTower.PipeConnector>();

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField(new GUIContent("Pipe Connectors",
            "A sleeve round the stem with a socket standing out of it level. A pipe's first or last node " +
            "can be linked into a socket from the Pipe panel's Socket drop down."), EditorStyles.miniBoldLabel);

        int remove = -1;
        for (int i = 0; i < edited.pipeConnectors.Count; i++)
        {
            var c = edited.pipeConnectors[i];
            if (c == null) continue;
            string key  = $"{context}:{i}";
            bool   open = s_openPipeConnectors.Contains(key);

            bool now;
            using (new EditorGUILayout.HorizontalScope())
            {
                bool changed = GUI.changed;
                now = EditorGUILayout.Foldout(open, $"Connector {i + 1}", true);
                GUI.changed = changed;
                if (GUILayout.Button(new GUIContent("×", "Remove this connector."), EditorStyles.miniButton,
                                     GUILayout.Width(22f)))
                    remove = i;
            }
            if (now != open)
            {
                if (now) s_openPipeConnectors.Add(key); else s_openPipeConnectors.Remove(key);
            }
            if (!now) continue;

            EditorGUI.indentLevel++;
            c.height = EditorGUILayout.FloatField(
                new GUIContent("Height", "How high the middle of the sleeve and socket stand up the stem, from " +
                                         "the stem's foot (the top of the ramps and bases)."), c.height);
            c.moreSockets ??= new System.Collections.Generic.List<float>();
            int sockets = EditorGUILayout.IntSlider(
                new GUIContent("Sockets", "How many sockets stand out of the sleeve, each its own way round " +
                                          "and each linkable by one pipe end. All the same size."),
                c.SocketCount, 1, LollipopTower.PipeConnector.MaxSockets);
            while (c.moreSockets.Count > sockets - 1) c.moreSockets.RemoveAt(c.moreSockets.Count - 1);
            while (c.moreSockets.Count < sockets - 1)   // a new one: a quarter round from the one before
                c.moreSockets.Add(Mathf.Repeat(c.SocketAround(c.moreSockets.Count) + 90f + 180f, 360f) - 180f);

            c.around = EditorGUILayout.Slider(
                new GUIContent(sockets > 1 ? "Socket 1 Around" : "Around",
                               "Which way the socket stands out, in degrees round the stem."),
                c.around, -180f, 180f);
            for (int s = 0; s < c.moreSockets.Count; s++)
                c.moreSockets[s] = EditorGUILayout.Slider(
                    new GUIContent($"Socket {s + 2} Around", "Which way this socket stands out, in degrees round the stem."),
                    c.moreSockets[s], -180f, 180f);
            c.sleeveRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                new GUIContent("Sleeve Radius", "Radius of the sleeve round the stem, out to its outside."),
                c.sleeveRadius));
            c.sleeveLength = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                new GUIContent("Sleeve Length", "How long the sleeve is, up the stem."), c.sleeveLength));
            c.socketRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
                new GUIContent("Socket Radius", "Radius of the socket, out to its outside."), c.socketRadius));
            c.socketLength = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Socket Length", "How far the socket stands out past the sleeve. A linked " +
                                                "pipe's end sits at its mouth."), c.socketLength));
            c.socketWall = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Socket Wall", "Thickness of the socket's wall — the bore is what is left " +
                                              "inside it. 0 = solid."), c.socketWall));
            EditorGUI.indentLevel--;
        }

        if (remove >= 0)
        {
            edited.pipeConnectors.RemoveAt(remove);
            GUI.changed = true;
        }

        if (GUILayout.Button(new GUIContent("Add Pipe Connector",
                                            "A sleeve and socket on the stem. The first is sized off the stem, " +
                                            "halfway up it; each one after copies the last, turned a quarter round."),
                             EditorStyles.miniButton))
        {
            var last = edited.pipeConnectors.Count > 0 ? edited.pipeConnectors[edited.pipeConnectors.Count - 1] : null;
            LollipopTower.PipeConnector made;
            if (last != null)
            {
                made = last.Clone();
                made.around = Mathf.Repeat(last.around + 90f + 180f, 360f) - 180f;
            }
            else
            {
                float r = Mathf.Max(0.001f, edited.stemRadius);
                made = new LollipopTower.PipeConnector
                {
                    height       = Mathf.Max(0f, edited.stemHeight) * 0.5f,
                    sleeveRadius = r * 1.75f,
                    sleeveLength = r * 2.5f,
                    socketRadius = r * 0.75f,
                    socketLength = r * 1.5f,
                    socketWall   = r * 0.2f,
                };
            }
            edited.pipeConnectors.Add(made);
            s_openPipeConnectors.Add($"{context}:{edited.pipeConnectors.Count - 1}");
            GUI.changed = true;
        }
    }

    // ─────────────────────────────────────────────
    // TEXTURE SCALE OVERRIDE
    // ─────────────────────────────────────────────

    internal const string SoulJuiceTankPresetFolder = "Assets/ScriptsData/DataScripts/SoulJuiceTankPresets";

    /// <summary>The same preset row as a lollipop's, for a soul juice tank — its sizes.</summary>
    private bool DrawSoulJuiceTankPresetRow(SoulJuiceTankPreset current, SoulJuiceTank tower,
                                        System.Action<SoulJuiceTankPreset> setPreset,
                                        System.Action<SoulJuiceTank> setTower)
        => DrawTowerPresetRow(current, tower, setPreset, setTower,
                              SoulJuiceTankPresetFolder, "Soul Juice Tank Preset", "Soul Juice Tank",
                              p => p.Build(), (p, t) => p.CopyFrom(t),
                              t => (t ?? new SoulJuiceTank()).Clone());

    /// <summary>
    /// A soul juice tank's fields: a lollipop's own (no Destruction), then its two hubs, the tap
    /// and the intake. Hands back an edited copy, so the caller writes it only inside its own
    /// change check.
    /// </summary>
    internal static SoulJuiceTank DrawSoulJuiceTankFields(SoulJuiceTank tower)
    {
        var edited = (tower ?? new SoulJuiceTank()).Clone();
        EditorGUI.BeginChangeCheck();

        var lolly = DrawLollipopTowerFields(edited.Lollipop(), withDestruction: false, withOrbShapes: false);
        edited.stemRadius      = lolly.stemRadius;      edited.stemHeight      = lolly.stemHeight;
        edited.orbRadius       = lolly.orbRadius;
        edited.baseRadius      = lolly.baseRadius;      edited.baseHeight      = lolly.baseHeight;
        edited.lowerRampHeight = lolly.lowerRampHeight; edited.lowerRampRadius = lolly.lowerRampRadius;
        edited.rampHeight      = lolly.rampHeight;
        edited.base2Radius     = lolly.base2Radius;     edited.base2Height     = lolly.base2Height;

        EditorGUILayout.LabelField("Top Hub", EditorStyles.miniBoldLabel);
        edited.topHubRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Radius", "Radius of the round hub on top of the orb, the intake comes up out of."),
            edited.topHubRadius));
        edited.topHubThickness = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "How far the top hub stands up past the orb."), edited.topHubThickness));

        EditorGUILayout.LabelField("Side Hub", EditorStyles.miniBoldLabel);
        edited.sideHubAround = EditorGUILayout.Slider(
            new GUIContent("Around", "Where the side hub sits round the orb, in degrees."),
            edited.sideHubAround, -180f, 180f);
        edited.sideHubRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Radius", "Radius of the round hub on the side of the orb, the tap comes out of."),
            edited.sideHubRadius));
        edited.sideHubThickness = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "How far the side hub stands out past the orb."), edited.sideHubThickness));

        EditorGUILayout.LabelField("Tap", EditorStyles.miniBoldLabel);
        edited.tapThickness = Mathf.Max(0.002f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "The tap's thickness, across the outside. Its bend is rounded to match it."),
            edited.tapThickness));
        edited.tapReach = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Reach Out", "How far the tap reaches out past the side hub before it turns down."),
            edited.tapReach));
        edited.tapDrop = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Drop", "How far the tap drops after it turns down."), edited.tapDrop));

        EditorGUILayout.LabelField("Intake", EditorStyles.miniBoldLabel);
        edited.intakeThickness = Mathf.Max(0.002f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "The intake's thickness, across the outside. Which pipe hub it goes " +
                                        "up to is picked on each pool, under Intake Hub."),
            edited.intakeThickness));

        // The edited copy has its own tap (Clone copies it), so it is changed in place.
        var tap = edited.tap ??= new SoulJuiceTap();

        EditorGUILayout.LabelField("Tap Waterfall", EditorStyles.miniBoldLabel);
        tap.pourSpeed = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Pour Speed", "World units per second the soul juice pours down from the spout to " +
                                         "the pool's water. Once it lands, the pool fills."), tap.pourSpeed));
        tap.width = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Width", "Width of the waterfall, as a multiplier on the tap's open mouth. 1 = exactly " +
                                    "the mouth. The zone covering it widens with it."), tap.width));
        tap.bottomRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Radius at Bottom", "The waterfall's radius where it meets the water, as a multiplier " +
                                               "on its radius at the spout. 1 = straight down; above 1 widens as " +
                                               "it falls, below 1 narrows."), tap.bottomRadius));
        tap.baseColour = EditorGUILayout.ColorField(
            new GUIContent("Base Colour", "The waterfall's colour under its grain — the darkest it gets; the " +
                                          "grain only lightens it."), tap.baseColour);
        tap.brightness = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Brightness", "Brightness of the waterfall's colour. Above 1 pushes it brighter " +
                                         "than the image."), tap.brightness));
        tap.grainSize = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Grain Size", "Width of one grain cell on the waterfall in world units. 0 = no " +
                                         "grain, plain Base Colour."), tap.grainSize));
        tap.grainStrength = EditorGUILayout.Slider(
            new GUIContent("Grain Strength", "How far the grain lifts the Base Colour towards white. 0 = no " +
                                             "grain, 1 = its lightest flecks are white."), tap.grainStrength, 0f, 1f);
        tap.grainSpeed = EditorGUILayout.FloatField(
            new GUIContent("Grain Speed", "World units per second the grain runs down the waterfall."), tap.grainSpeed);

        EditorGUILayout.LabelField("Tap Splash", EditorStyles.miniBoldLabel);
        tap.splashInterval = Mathf.Max(0.02f, EditorGUILayout.FloatField(
            new GUIContent("Interval", "Seconds between one splash and the next where the waterfall meets " +
                                       "the water. The splash prefab is Tap Splash Prefab on the Travelling " +
                                       "Soul Fish Controller."), tap.splashInterval));
        tap.splashSize = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Size", "Size of the splash, as a multiplier on the prefab's own. 1 = as the " +
                                   "prefab is."), tap.splashSize));
        tap.splashHeight = EditorGUILayout.FloatField(
            new GUIContent("Height", "World units the splash sits above (or, negative, below) where the " +
                                     "waterfall meets the water."), tap.splashHeight);
        tap.splashLifetimeMin = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Lifetime Min", "Shortest time, in seconds, a splash drop lives. Each drop gets a " +
                                           "time between this and Lifetime Max. Needs the splash's VFX Graph " +
                                           "to expose a float named \"Lifetime Min\"."), tap.splashLifetimeMin));
        tap.splashLifetimeMax = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Lifetime Max", "Longest time, in seconds, a splash drop lives. Needs the splash's " +
                                           "VFX Graph to expose a float named \"Lifetime Max\"."), tap.splashLifetimeMax));
        tap.splashCellDensityStart = EditorGUILayout.FloatField(
            new GUIContent("Cell Density Start", "How dense the splash's Voronoi cells are as a drop starts out — " +
                                                 "the low end of the range it grows through over its life. Needs " +
                                                 "the splash's VFX Graph to expose a float named \"Cell Density " +
                                                 "Start\"."), tap.splashCellDensityStart);
        tap.splashCellDensityEnd = EditorGUILayout.FloatField(
            new GUIContent("Cell Density End", "How dense the splash's Voronoi cells are as a drop dies — higher " +
                                               "is smaller cells. Needs the splash's VFX Graph to expose a float " +
                                               "named \"Cell Density End\"."), tap.splashCellDensityEnd);
        tap.splashMaxRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Max Radius", "The size of the round shape the splash's Voronoi cells are cut into. " +
                                         "Needs the splash's VFX Graph to expose a float named \"Max Radius\"."),
            tap.splashMaxRadius));

        EditorGUILayout.LabelField("Pool Fill", EditorStyles.miniBoldLabel);
        tap.poolFillRadius = EditorGUILayout.Slider(
            new GUIContent("Pool Fill Radius", "How far across the pool's water round the tower the zone fills: " +
                                               "0 = the island's edge, 1 = the pool's outer edge. Worked out from " +
                                               "each pool's own size. Not affected by the soul zone's Width."),
            tap.poolFillRadius, 0f, 1f);
        tap.poolFillEdgeSoftness = EditorGUILayout.Slider(
            new GUIContent("Edge Softness", "How much of the pool fill fades out softly at its edge, as a part " +
                                            "of its radius in from the edge: 0 = a hard edge, 1 = soft all the " +
                                            "way from the middle. In place of the soul zone's Fade Start."),
            tap.poolFillEdgeSoftness, 0f, 1f);
        tap.poolFillBrightness = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Brightness", "Brightness of the zone filling the pool's water round the tower, in " +
                                         "place of the soul zone's Brightness. Above 1 pushes it brighter than " +
                                         "the image. Only the colour — how much of the water it covers stays " +
                                         "the same."), tap.poolFillBrightness));
        tap.poolFillGrainSize = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Grain Size", "Width of one grain cell on the pool fill in world units, in place of " +
                                         "the soul zone's Grain Size. 0 = no grain, plain Base Colour."),
            tap.poolFillGrainSize));
        tap.poolFillGrainStrength = EditorGUILayout.Slider(
            new GUIContent("Grain Strength", "How far the pool fill's grain lifts the Base Colour towards white. " +
                                             "0 = no grain, 1 = its lightest flecks are white."),
            tap.poolFillGrainStrength, 0f, 1f);
        tap.poolFillGrainSpeed = EditorGUILayout.FloatField(
            new GUIContent("Grain Speed", "World units per second the grain spreads out across the pool fill " +
                                          "in circles from where the tap's waterfall meets the water."),
            tap.poolFillGrainSpeed);

        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    internal const string SoulFishBowlPresetFolder = "Assets/ScriptsData/DataScripts/SoulFishBowlPresets";

    /// <summary>The same preset row as a lollipop's, for a soul fish bowl — its sizes.</summary>
    private bool DrawSoulFishBowlPresetRow(SoulFishBowlPreset current, SoulFishBowl tower,
                                           System.Action<SoulFishBowlPreset> setPreset,
                                           System.Action<SoulFishBowl> setTower)
        => DrawTowerPresetRow(current, tower, setPreset, setTower,
                              SoulFishBowlPresetFolder, "Soul Fish Bowl Preset", "Soul Fish Bowl",
                              p => p.Build(), (p, t) => p.CopyFrom(t),
                              t => (t ?? new SoulFishBowl()).Clone());

    /// <summary>
    /// A soul fish bowl's base, column and bowl fields. Hands back an edited copy, so the caller
    /// writes it only inside its own change check.
    /// </summary>
    internal static SoulFishBowl DrawSoulFishBowlFields(SoulFishBowl tower)
    {
        var edited = (tower ?? new SoulFishBowl()).Clone();
        EditorGUI.BeginChangeCheck();

        EditorGUILayout.LabelField("Base", EditorStyles.miniBoldLabel);
        edited.baseRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Base Radius", "Radius of the round base the column stands on."), edited.baseRadius));
        edited.baseHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Base Height", "Height of the round base. 0 = no base, and the column stands on the ground."),
            edited.baseHeight));
        edited.rampHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Ramp Height", "Height of the ramp on top of the base, sloping in from the base radius " +
                                          "to the base 2 radius. 0 = no ramp."), edited.rampHeight));
        edited.base2Radius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Base 2 Radius", "Radius of the second base on top of the ramp — and the radius the ramp slopes in to."),
            edited.base2Radius));
        edited.base2Height = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Base 2 Height", "Height of the second base, on top of the ramp. 0 = no second base."),
            edited.base2Height));

        EditorGUILayout.LabelField("Column", EditorStyles.miniBoldLabel);
        edited.columnRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Column Radius", "Radius of the column holding the bowl up."), edited.columnRadius));
        edited.columnHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Column Height", "Height of the column, from the top of the base up to where the " +
                                            "bowl's underside closes onto it."), edited.columnHeight));

        EditorGUILayout.LabelField("Bowl", EditorStyles.miniBoldLabel);
        edited.bowlRadius = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Bowl Radius", "Radius of the bowl, out to its outer wall."), edited.bowlRadius));
        edited.rimWidth = Mathf.Max(0.005f, EditorGUILayout.FloatField(
            new GUIContent("Rim Width", "Width of the flat rim round the top of the bowl."), edited.rimWidth));
        edited.bandHeight = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Band Height", "Height of the straight outer wall below the rim, before the underside " +
                                          "curves in. 0 = the curve starts right at the rim."), edited.bandHeight));
        edited.undersideDepth = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Underside Depth", "How far the curved underside drops, from the band down to the column."),
            edited.undersideDepth));
        edited.basinDepth = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Basin Depth", "How deep the basin inside the rim is at its middle. Kept above the " +
                                          "underside, so it never breaks through the bottom."), edited.basinDepth));
        edited.waterDrop = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Water Drop", "How far below the rim the water in the bowl sits. Less than the " +
                                         "basin depth, or there is no water."), edited.waterDrop));
        edited.holeRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Hole Radius", "Radius of the hole in the middle of the basin, seen once the water " +
                                          "has drained. 0 = no hole."), edited.holeRadius));

        if (edited.BasinDepth < edited.basinDepth - 0.0001f)
            EditorGUILayout.LabelField($"Basin held to {edited.BasinDepth:F3} so it stays above the underside.",
                                       EditorStyles.miniLabel);
        if (edited.WaterRadius <= 0.0001f)
            EditorGUILayout.LabelField("Water Drop is as deep as the basin — there is no water for the souls " +
                                       "to swim in.", EditorStyles.miniLabel);

        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    /// <summary>
    /// A turret's body and nose fields. Hands back an edited copy, so the caller writes
    /// it only inside its own change check.
    /// </summary>
    internal static TurretTower DrawTurretTowerFields(TurretTower turret)
    {
        var edited = (turret ?? new TurretTower()).Clone();
        EditorGUI.BeginChangeCheck();

        edited.body = DrawLollipopTowerFields(edited.body, withDestruction: false, withOrbShapes: false);

        EditorGUILayout.LabelField("Nose", EditorStyles.miniBoldLabel);
        edited.noseLength = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Nose Length", "How far the nose reaches out past the orb's surface."),
            edited.noseLength));
        edited.noseOuterRadius = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Nose Radius", "Radius of the outside of the nose."), edited.noseOuterRadius));
        edited.noseInnerRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Hollow Radius", "Radius of the hollow down the middle of the nose. 0 = solid."),
            edited.noseInnerRadius));
        edited.restPitch = EditorGUILayout.FloatField(
            new GUIContent("Rest Pitch", "How far the nose is tilted up from level, in degrees, as it is " +
                                         "built — and where it starts before the animation moves it."),
            edited.restPitch);

        EditorGUILayout.LabelField("How every turret moves is set on the scene's Turret Tower Animation.",
                                   EditorStyles.miniLabel);

        if (EditorGUI.EndChangeCheck()) s_towerFieldsEdited = true;
        return edited;
    }

    // ── Sizes for the canvas and the perch, whichever kind stands there ──

    // A soul juice tank is sized for the canvas by its orb, a soul fish bowl by its bowl — what is
    // seen from above.
    private static float PoolTowerCanvasRadius(LevelSelectDesignerData.DesignerPool pool)
        => pool.towerKind == LevelSelectDesignerData.TowerKind.SoulJuiceTank
            ? (pool.soulJuiceTank ?? new SoulJuiceTank()).Scaled(pool.towerScale).orbRadius
         : pool.towerKind == LevelSelectDesignerData.TowerKind.SoulFishBowl
            ? (pool.soulFishBowl ?? new SoulFishBowl()).Scaled(pool.towerScale).bowlRadius
            : TowerOrbRadius(pool.towerKind, pool.tower, pool.turret, pool.towerScale);

    private static float TowerTopY(LevelSelectDesignerData.TowerKind kind, LollipopTower tower,
                                   TurretTower turret, float scale)
        => kind == LevelSelectDesignerData.TowerKind.Turret
            ? (turret ?? new TurretTower()).Scaled(scale).TopY
            : (tower  ?? new LollipopTower()).Scaled(scale).TopY;

    /// <summary>The tower toggle and sizes for the selected pool, in the Pools list.</summary>
    private void DrawPoolTowerFields(LevelSelectDesignerData.DesignerPool pool)
    {
        float island = _data.PoolShapeFor(pool).islandRadius;

        EditorGUI.BeginChangeCheck();
        bool hasTower = EditorGUILayout.Toggle(
            new GUIContent("Tower", "Stand a tower in the middle of the island — a lollipop or a turret."),
            pool.hasTower);

        var            kind   = pool.towerKind;
        LollipopTower  tower  = pool.tower;
        TurretTower    turret = pool.turret;
        SoulJuiceTank souls  = pool.soulJuiceTank;
        SoulFishBowl   fishBowl = pool.soulFishBowl;
        string         tankHub  = pool.tankHubId;
        NomKabarTree   nkTree = pool.nomKabarTree;
        float          nkTurn = pool.nomKabarTreeTurn;
        float          scale  = pool.towerScale;
        var            perch  = pool.towerPerch;
        if (hasTower)
        {
            if (island <= LevelSelectDesignerData.PoolTowerMinIsland)
                EditorGUILayout.LabelField(
                    "This pool has no island — a tower is only built on one.",
                    EditorStyles.miniLabel);

            // A NomKabarTree is a natural feature, so only a natural pool offers one — a pool that
            // already has one keeps showing it, so it can be changed back.
            bool natural = IsNaturalRun(PoolPath(pool));
            kind = DrawTowerKindField(pool.towerKind, allowSoulJuiceTank: true,
                                      allowNomKabarTree: natural ||
                                                         pool.towerKind == LevelSelectDesignerData.TowerKind.NomKabarTree);
            if (kind == LevelSelectDesignerData.TowerKind.NomKabarTree)
            {
                if (!natural)
                    EditorGUILayout.LabelField("This pool's river is no longer a natural run — the tree still stands.",
                                               EditorStyles.wordWrappedMiniLabel);

                // First picked, it starts as the Default NomKabarTree.
                if (nkTree == null || nkTree.IsUnset)
                {
                    Undo.RecordObject(_data, "Fill NomKabar Tree");
                    pool.nomKabarTree = DefaultNomKabarTree();
                    MarkDirty();
                }

                DrawNomKabarTreePresetRow(pool.nomKabarTreePreset, pool.nomKabarTree,
                                          p => pool.nomKabarTreePreset = p, t => pool.nomKabarTree = t);
                scale  = DrawLollipopScaleField(pool.towerScale);
                nkTurn = EditorGUILayout.Slider(
                    new GUIContent("Turn", "How far the whole tree is turned about its stem, in degrees."),
                    pool.nomKabarTreeTurn, 0f, 360f);
                nkTree = DrawPlacedNomKabarTreeFields(pool.nomKabarTree, pool.nomKabarTreePreset,
                                                      "Pool:" + pool.nodeId);
            }
            else if (kind == LevelSelectDesignerData.TowerKind.SoulJuiceTank)
            {
                DrawSoulJuiceTankPresetRow(pool.soulJuiceTankPreset, pool.soulJuiceTank,
                                       p => pool.soulJuiceTankPreset = p, t => pool.soulJuiceTank = t);
                souls = pool.soulJuiceTank;   // read back: picking a preset just loaded it
                scale = DrawLollipopScaleField(pool.towerScale);
                tankHub = DrawTankIntakeHubField(pool);
                DrawSoulJuiceTankRoutesNote(pool);
            }
            else if (kind == LevelSelectDesignerData.TowerKind.SoulFishBowl)
            {
                DrawSoulFishBowlPresetRow(pool.soulFishBowlPreset, pool.soulFishBowl,
                                          p => pool.soulFishBowlPreset = p, t => pool.soulFishBowl = t);
                fishBowl = pool.soulFishBowl;   // read back: picking a preset just loaded it
                scale    = DrawLollipopScaleField(pool.towerScale);
            }
            else if (kind == LevelSelectDesignerData.TowerKind.Turret)
            {
                DrawTurretPresetRow(pool.turretPreset, pool.turret,
                                    p => pool.turretPreset = p, t => pool.turret = t);
                turret = pool.turret;   // read back: picking a preset just loaded it
                scale  = DrawLollipopScaleField(pool.towerScale);
            }
            else
            {
                DrawLollipopPresetRow(pool.towerPreset, pool.tower,
                                      p => pool.towerPreset = p, t => pool.tower = t);
                tower = pool.tower;   // read back: picking a preset just loaded it
                bool  texOn    = pool.towerTextureScaleOverride;
                float texScale = pool.towerTextureScale;
                if (DrawTextureScaleOverrideField(ref texOn, ref texScale, LollipopDesignation(pool.towerPowerWarpEffect)))
                {
                    Undo.RecordObject(_data, "Edit Texture Scale Override");
                    pool.towerTextureScaleOverride = texOn;
                    pool.towerTextureScale         = texScale;
                    MarkDirty();
                    ApplyTextureScaleOverrideLive(PoolTowerMeshName(pool), texOn, texScale);
                }
                bool warp       = pool.towerPowerWarpEffect;
                var  warpPreset = pool.towerPowerWarpPreset;
                if (DrawPowerWarpTick(PoolTowerMeshName(pool), ref warp, ref warpPreset))
                {
                    bool tickChanged = warp != pool.towerPowerWarpEffect;
                    Undo.RecordObject(_data, "Edit Power Warp Effect");
                    pool.towerPowerWarpEffect = warp;
                    pool.towerPowerWarpPreset = warpPreset;
                    MarkDirty();
                    ApplyPowerWarpLive(PoolTowerMeshName(pool), warp, warpPreset);
                    // Ticked lollipops wear the Power Warp Lollipops stone, baked: a rebuild.
                    if (tickChanged) RebuildAfterTowerEdit(pool, () => RebuildPoolTower(pool));
                }
                scale = DrawLollipopScaleField(pool.towerScale);
            }

            // The fish bowl has no perch: its top is water. The tank's perch is on its tap.
            if (kind != LevelSelectDesignerData.TowerKind.SoulFishBowl)
                perch = DrawPerchBlock(pool.towerPerch);
        }

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Pool Tower");
            string oldHub = pool.tankHubId;
            pool.hasTower   = hasTower;
            pool.towerKind  = kind;
            pool.tower      = tower;
            pool.turret     = turret;
            pool.soulJuiceTank  = souls;
            pool.soulFishBowl   = fishBowl;
            pool.tankHubId      = tankHub;

            // The hub let go of turns its ring back to its own side.
            if (oldHub != tankHub && FindPipeHub(oldHub, out var oldPipe, out _)) BuildPipeIfGenerated(oldPipe);
            pool.nomKabarTree     = kind == LevelSelectDesignerData.TowerKind.NomKabarTree ? nkTree : pool.nomKabarTree;
            pool.nomKabarTreeTurn = nkTurn;
            pool.towerScale = scale;
            pool.towerPerch = perch;
            MarkDirty();
            RebuildAfterTowerEdit(pool, () => RebuildPoolTower(pool));
        }

        if (pool.hasTower && OcclusionToggle(ref pool.occlusion, ref pool.occlusionStyle)) RebuildPoolTower(pool);

        // Outside the tower's change check — the cinematic is written onto the tower, never rebuilds it.
        if (pool.hasTower && pool.towerKind == LevelSelectDesignerData.TowerKind.SoulJuiceTank)
            DrawTowerCinematic(pool);
    }

    /// <summary>Which soul juice paths begin at this tank.</summary>
    private void DrawSoulJuiceTankRoutesNote(LevelSelectDesignerData.DesignerPool pool)
    {
        var starting = _data.soulRoutes.FindAll(r => r != null && r.originNodeId == pool.nodeId);
        if (starting.Count == 0)
        {
            EditorGUILayout.LabelField("No soul route starts here yet — pick this tank as a route's origin " +
                                       "in Souls mode.", EditorStyles.wordWrappedMiniLabel);
            return;
        }

        foreach (var route in starting)
            EditorGUILayout.LabelField($"Route '{route.displayName}' starts here.", EditorStyles.miniLabel);
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    /// <summary>
    /// Builds, rebuilds or clears one pool's tower, under the generated pool it belongs to. Does
    /// nothing when that pool has not been generated.
    /// </summary>
    private void RebuildPoolTower(LevelSelectDesignerData.DesignerPool pool)
    {
        if (EditorApplication.isPlaying) // DEBUG: a tank rebuilt mid-game hides its waterfall
            Debug.Log($"[Designer DEBUG] RebuildPoolTower in play on '{pool?.nodeId}' (frame {Time.frameCount}).");
        if (HeldByGenerateLock("RebuildPoolTower", pool?.nodeId)) return;
        if (pool == null || string.IsNullOrEmpty(pool.nodeId)) return;

        string poolName = PoolMeshName(pool);
        var record = FindObjectsOfType<RiverPoolMesh>().FirstOrDefault(r => r.meshAssetName == poolName);
        if (record == null) return;

        // The tower goes on the pool's own object, beside the pool mesh rather than inside it.
        Transform poolRoot = record.transform.parent != null ? record.transform.parent : record.transform;

        string    towerName = PoolTowerMeshName(pool);
        Transform existing  = poolRoot.Find(towerName);

        // Only a lollipop carries the Power Warp marker — whatever stands here now puts it back if it is one.
        if (existing != null) MarkPowerWarp(existing.gameObject, null, false, null, null);
        // And only a lollipop carries Pipe Connector sockets.
        if (existing != null) MarkPipeSockets(existing.gameObject, null, null);

        bool isTurret = pool.towerKind == LevelSelectDesignerData.TowerKind.Turret;
        bool isSouls  = pool.towerKind == LevelSelectDesignerData.TowerKind.SoulJuiceTank;
        bool isBowl   = pool.towerKind == LevelSelectDesignerData.TowerKind.SoulFishBowl;
        bool isTree   = pool.towerKind == LevelSelectDesignerData.TowerKind.NomKabarTree;
        bool wanted   = pool.hasTower &&
                        (isTree   ? pool.nomKabarTree != null && !pool.nomKabarTree.IsUnset :
                         isSouls  ? pool.soulJuiceTank != null :
                         isBowl   ? pool.soulFishBowl != null :
                         isTurret ? pool.turret != null : pool.tower != null) &&
                        record.islandRadius > LevelSelectDesignerData.PoolTowerMinIsland;

        // A tower of another kind is cleared rather than reused — their pieces differ. A tank
        // built before 2026-10-26 still has a bowl, so it is cleared and built again as well.
        if (existing != null &&
            (!wanted ||
             (existing.GetComponent<TurretTowerController>() != null) != isTurret ||
             (existing.GetComponent<SoulJuiceTankBowl>() != null) != isSouls ||
             (existing.Find(SoulJuiceTankBowlChild) != null) != isBowl))
        {
            Undo.DestroyObjectImmediate(existing.gameObject);
            existing = null;
        }
        if (!wanted)
        {
            // A tank taken away lets go of its hub, so the ring goes back to its own side.
            if (FindPipeHub(pool.tankHubId, out var freed, out _)) BuildPipeIfGenerated(freed);
            return;
        }

        if (isBowl)
        {
            var bowlBuilt = PlaceSoulFishBowl(poolRoot, towerName, pool.soulFishBowl.Scaled(pool.towerScale),
                                              _data.ProfileFor(_data.PoolRiverName(pool)), existing?.gameObject,
                                              pool.soulFishBowlPreset);
            if (bowlBuilt == null) return;

            // The island top is flush with the rim, which is the pool's origin.
            bowlBuilt.transform.localPosition = Vector3.zero;
            bowlBuilt.transform.localRotation = Quaternion.identity;
            bowlBuilt.transform.localScale    = Vector3.one;
            ApplyOcclusion(bowlBuilt, pool.occlusion, pool.occlusionStyle);
            AssetDatabase.SaveAssets();
            return;
        }

        if (isTree)
        {
            GameObject treeGO = existing != null ? existing.gameObject : null;
            if (treeGO == null)
            {
                treeGO = new GameObject(towerName);
                Undo.RegisterCreatedObjectUndo(treeGO, "Generate Pool NomKabar Tree");
                treeGO.transform.SetParent(poolRoot, false);
            }

            // The island top is flush with the rim, which is the pool's origin. Placed before the
            // mesh is built, since the landscape noise it wears is read where it stands.
            treeGO.transform.localPosition = Vector3.zero;
            treeGO.transform.localRotation = Quaternion.Euler(0f, pool.nomKabarTreeTurn, 0f);
            treeGO.transform.localScale    = Vector3.one;

            var placedTree = PlacedNomKabarTree(pool.nomKabarTree, pool.towerScale);
            var built      = placedTree.Build();
            ApplyLandscapeNoise(built, treeGO.transform.localToWorldMatrix);
            var treeMesh = SaveGeneratedMesh(towerName, built, pool.nomKabarTreePreset);
            if (treeMesh == null) return;
            SetTurretPiece(treeGO, treeMesh, NomKabarTreeMaterial());

            // She lands on top of the highest TreeNodeEnd.
            ApplyPerch(treeGO, pool.towerPerch, NomKabarTreePerchTip(placedTree));
            ApplyOcclusion(treeGO, pool.occlusion, pool.occlusionStyle);
            AssetDatabase.SaveAssets();
            return;
        }

        if (isSouls)
        {
            var placedTank = pool.soulJuiceTank.Scaled(pool.towerScale);
            var built = PlaceSoulJuiceTank(poolRoot, towerName, pool.nodeId, placedTank, existing?.gameObject,
                                           pool.soulJuiceTankPreset);
            if (built == null) return;

            // The island top is flush with the rim, which is the pool's origin.
            built.transform.localPosition = Vector3.zero;
            built.transform.localRotation = Quaternion.identity;
            built.transform.localScale    = Vector3.one;

            // The flow falls from the tap to the pool's water, which sits Water Level below the rim.
            Vector3 surface = record.transform.TransformPoint(Vector3.down * _data.waterLevel);
            PlaceSoulJuiceTankFlow(built, placedTank, built.transform.InverseTransformPoint(surface).y,
                                   pool.soulJuiceTankPreset);

            // Its hub's ring turns to face where the tank now stands, then the intake is laid to it.
            if (FindPipeHub(pool.tankHubId, out var linked, out _)) BuildPipeIfGenerated(linked);
            RebuildTankIntake(pool);

            AddSoulJuiceTankRelease(built, record.islandRadius,
                                HasTowerCinematic(pool) ? pool.towerCinematicPreset : null,
                                pool.towerTriggersEvent);
            PlaceSoulJuiceTankTapPerch(built, pool.towerPerch, placedTank);
            ApplyOcclusion(built, pool.occlusion, pool.occlusionStyle);

            AssetDatabase.SaveAssets();
            return;
        }

        if (isTurret)
        {
            var turret = pool.turret.Scaled(pool.towerScale);
            var built  = PlaceTurret(poolRoot, towerName, turret, _data.riverMaterial, existing?.gameObject,
                                     pool.turretPreset);
            if (built == null) return;

            // The island top is flush with the rim, which is the pool's origin.
            built.transform.localPosition = Vector3.zero;
            built.transform.localRotation = Quaternion.identity;
            built.transform.localScale    = Vector3.one;

            ApplyPerch(built, pool.towerPerch, Vector3.up * turret.TopY);
            MarkLollipopHoles(built, null, 0f);
            ApplyOcclusion(built, pool.occlusion, pool.occlusionStyle);
            AssetDatabase.SaveAssets();
            return;
        }

        var placed = pool.tower.Scaled(pool.towerScale);
        var mesh   = SaveGeneratedMesh(towerName, placed.Build(LollipopShadingForBuild(pool.towerPowerWarpEffect)),
                                       LollipopPresets(pool.towerPreset, placed));
        if (mesh == null) return;

        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(towerName);
            Undo.RegisterCreatedObjectUndo(go, "Generate Pool Tower");
            go.transform.SetParent(poolRoot, false);
        }

        // The island top is flush with the rim, which is the pool's origin.
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale    = Vector3.one;

        var filter = go.GetComponent<MeshFilter>();
        if (filter == null) filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        EditorUtility.SetDirty(filter);

        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _data.riverMaterial;
        EditorUtility.SetDirty(renderer);

        // A tower in the middle of an island is about the most inviting thing on the map to land
        // on, so it carries its own perch block. The tip is the top of the orb.
        ApplyPerch(go, pool.towerPerch, Vector3.up * placed.TopY);
        MarkLollipopHoles(go, pool.towerPreset, pool.towerScale);
        MarkTextureScaleOverride(go, towerName, pool.towerTextureScaleOverride, pool.towerTextureScale,
                                 LollipopDesignation(pool.towerPowerWarpEffect));
        MarkPowerWarp(go, towerName, pool.towerPowerWarpEffect, pool.towerPowerWarpPreset, placed);
        MarkPipeSockets(go, towerName, placed);
        ApplyOcclusion(go, pool.occlusion, pool.occlusionStyle);

        AssetDatabase.SaveAssets();
    }

    private void RebuildPoolTowers()
    {
        if (HeldByGenerateLock("RebuildPoolTowers")) return;
        foreach (var pool in _data.pools) RebuildPoolTower(pool);
    }

    private static string PoolTowerMeshName(LevelSelectDesignerData.DesignerPool pool)
        => $"PoolTower_{SanitiseAssetName(pool.nodeId)}";

    // ─────────────────────────────────────────────
    // ARENA CENTRE TOWER
    // ─────────────────────────────────────────────

    private const string ArenaCentreTowerChild = "CentreTower";

    /// <summary>The Centre Tower toggle and sizes for the selected arena, under its Wall.</summary>
    private void DrawArenaCentreTowerFields(LevelSelectDesignerData.DesignerArena arena)
    {
        EditorGUI.BeginChangeCheck();
        bool hasTower = EditorGUILayout.Toggle(
            new GUIContent("Centre Tower", "Stand a lollipop tower in the middle of the arena, its base on the water."),
            arena.hasCentreTower);

        LollipopTower tower = arena.centreTower;
        float         scale = arena.centreTowerScale;
        if (hasTower)
        {
            DrawLollipopPresetRow(arena.centreTowerPreset, arena.centreTower,
                                  p => arena.centreTowerPreset = p, t => arena.centreTower = t);
            tower = arena.centreTower;   // read back: picking a preset just loaded it
            bool  texOn    = arena.centreTowerTextureScaleOverride;
            float texScale = arena.centreTowerTextureScale;
            if (DrawTextureScaleOverrideField(ref texOn, ref texScale, LollipopDesignation(arena.centreTowerPowerWarpEffect)))
            {
                Undo.RecordObject(_data, "Edit Texture Scale Override");
                arena.centreTowerTextureScaleOverride = texOn;
                arena.centreTowerTextureScale         = texScale;
                MarkDirty();
                ApplyTextureScaleOverrideLive(ArenaCentreTowerMeshName(arena), texOn, texScale);
            }
            bool warp       = arena.centreTowerPowerWarpEffect;
            var  warpPreset = arena.centreTowerPowerWarpPreset;
            if (DrawPowerWarpTick(ArenaCentreTowerMeshName(arena), ref warp, ref warpPreset))
            {
                bool tickChanged = warp != arena.centreTowerPowerWarpEffect;
                Undo.RecordObject(_data, "Edit Power Warp Effect");
                arena.centreTowerPowerWarpEffect = warp;
                arena.centreTowerPowerWarpPreset = warpPreset;
                MarkDirty();
                ApplyPowerWarpLive(ArenaCentreTowerMeshName(arena), warp, warpPreset);
                // Ticked lollipops wear the Power Warp Lollipops stone, baked: a rebuild.
                if (tickChanged) RebuildAfterTowerEdit(arena, () => RebuildArenaCentreTower(arena));
            }
            scale = DrawLollipopScaleField(arena.centreTowerScale);
        }

        if (!EditorGUI.EndChangeCheck()) return;

        Undo.RecordObject(_data, "Edit Arena Centre Tower");
        arena.hasCentreTower   = hasTower;
        arena.centreTower      = tower;
        arena.centreTowerScale = scale;
        MarkDirty();
        RebuildAfterTowerEdit(arena, () => RebuildArenaCentreTower(arena));
    }

    /// <summary>
    /// Builds, rebuilds or clears one arena's centre tower, as a child of its generated wall. The
    /// wall's origin is the arena centre on the water surface, so that is where the tower's base
    /// stands. Does nothing when the wall has not been generated.
    /// </summary>
    private void RebuildArenaCentreTower(LevelSelectDesignerData.DesignerArena arena)
    {
        if (HeldByGenerateLock("RebuildArenaCentreTower", arena?.nodeId)) return;
        if (arena == null || string.IsNullOrEmpty(arena.nodeId)) return;

        var wall = FindObjectsOfType<LevelSelectArenaWallMesh>().FirstOrDefault(w => w.nodeId == arena.nodeId);
        if (wall == null) return;

        Transform existing = wall.transform.Find(ArenaCentreTowerChild);
        if (!arena.hasCentreTower || arena.centreTower == null)
        {
            if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
            return;
        }

        // Standing on the water, the rivers' rim top — what the waterline shading is placed off —
        // is the water's depth above its base.
        var placed = arena.centreTower.Scaled(arena.centreTowerScale);
        var mesh   = SaveGeneratedMesh(ArenaCentreTowerMeshName(arena),
                                       placed.Build(LollipopShadingForBuild(arena.centreTowerPowerWarpEffect),
                                                    BoatSplineDrop),
                                       LollipopPresets(arena.centreTowerPreset, placed));
        if (mesh == null) return;

        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(ArenaCentreTowerChild);
            Undo.RegisterCreatedObjectUndo(go, "Generate Arena Centre Tower");
            go.transform.SetParent(wall.transform, false);
        }

        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale    = Vector3.one;
        SetTurretPiece(go, mesh, _data.riverMaterial);
        MarkLollipopHoles(go, arena.centreTowerPreset, arena.centreTowerScale);
        MarkTextureScaleOverride(go, ArenaCentreTowerMeshName(arena),
                                 arena.centreTowerTextureScaleOverride, arena.centreTowerTextureScale,
                                 LollipopDesignation(arena.centreTowerPowerWarpEffect));
        MarkPowerWarp(go, ArenaCentreTowerMeshName(arena), arena.centreTowerPowerWarpEffect, arena.centreTowerPowerWarpPreset, placed);
        MarkPipeSockets(go, ArenaCentreTowerMeshName(arena), placed);

        AssetDatabase.SaveAssets();
    }

    private static string ArenaCentreTowerMeshName(LevelSelectDesignerData.DesignerArena arena)
        => $"ArenaCentreTower_{SanitiseAssetName(arena.nodeId)}";

    private const string SoulJuiceTankBowlChild  = "Bowl";
    private const string SoulJuiceTankWaterChild = "Water";

    private const string SoulJuiceTankIntakeChild = "Intake";

    /// <summary>
    /// Builds a soul juice tank under <paramref name="parent"/>, base at its origin: the body
    /// (lollipop, both hubs and the tap) on the root. The intake is an "Intake" child laid by
    /// <see cref="RebuildTankIntake"/> once the root is placed, since it reaches out to a pipe.
    /// The root carries a <see cref="SoulJuiceTankBowl"/> with no water, so the runtime knows
    /// which pool the tank stands in.
    ///
    /// <paramref name="reuse"/>, when given, is one built before — its pieces are refilled. The
    /// body mesh is saved as <paramref name="name"/>. The caller places the root.
    /// </summary>
    private GameObject PlaceSoulJuiceTank(Transform parent, string name, string poolNodeId, SoulJuiceTank placed,
                                          GameObject reuse = null, SoulJuiceTankPreset preset = null)
    {
        var bodyMesh = SaveGeneratedMesh(name, placed.BuildBody(StoneShadingForBuild), preset);
        if (bodyMesh == null) return null;

        GameObject go = reuse;
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Generate Soul Juice Tank");
            go.transform.SetParent(parent, false);
        }
        SetTurretPiece(go, bodyMesh, _data.riverMaterial);

        // Which pool the tank stands in, for the runtime to read. No bowl, so no water.
        var marker = go.GetComponent<SoulJuiceTankBowl>();
        if (marker == null) marker = Undo.AddComponent<SoulJuiceTankBowl>(go);
        marker.poolNodeId  = poolNodeId;
        marker.water       = null;
        marker.waterRadius = 0f;
        marker.innerRadius = 0f;
        marker.basinDepth  = 0f;
        marker.waterDrop   = 0f;
        marker.emptyDrop   = 0f;
        EditorUtility.SetDirty(marker);

        return go;
    }

    private const string SoulJuiceTankFlowChild = "Flow";

    /// <summary>
    /// The soul juice that pours from the tank's tap when it is released: a "Flow" child at the
    /// tap's mouth, in the river water material, falling to <paramref name="waterY"/> (the pool's
    /// water, in the tank's own space). Left hidden — the runtime pours it out down its y scale,
    /// then fills the pool out from under it. A mouth at or below the water gets no flow. The
    /// tank's Tap Waterfall and Tap Splash go on the marker with it, and the preset it came from.
    /// </summary>
    private void PlaceSoulJuiceTankFlow(GameObject tank, SoulJuiceTank placed, float waterY,
                                        SoulJuiceTankPreset preset)
    {
        var     marker = tank.GetComponent<SoulJuiceTankBowl>();
        marker.tap    = (placed.tap ?? new SoulJuiceTap()).Clone();
        marker.preset = preset;
        Vector3 mouth  = placed.TapMouth;
        float   length = mouth.y - waterY;
        if (length <= 0f)
        {
            Transform old = tank.transform.Find(SoulJuiceTankFlowChild);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            marker.flow = null;
            marker.flowRadius = marker.flowLength = 0f;
            EditorUtility.SetDirty(marker);
            return;
        }

        var mesh = SaveGeneratedMesh(tank.name + "_Flow", placed.BuildFlow());
        if (mesh == null) return;

        Transform flow = TurretChild(tank.transform, SoulJuiceTankFlowChild);
        flow.localPosition = mouth;
        flow.localRotation = Quaternion.identity;
        flow.localScale    = new Vector3(1f, length, 1f);
        SetTurretPiece(flow.gameObject, mesh, _data.waterMaterial);
        SetWaterSorting(flow.gameObject, PoolWaterSortingLayer, 0);
        flow.gameObject.SetActive(false);

        marker.flow       = flow;
        marker.flowRadius = placed.TapMouthRadius;
        marker.flowLength = length;
        EditorUtility.SetDirty(marker);
    }

    private const string SoulJuiceTankTapPerchChild = "TapPerch";

    /// <summary>
    /// The angel's perch on top of the tank's tap. Kept on its own "TapPerch" child at the tank's
    /// origin rather than on the tank, since the tank already carries the release's interact
    /// point — a talking perch would otherwise take that prompt over. Perch off = no child.
    /// </summary>
    private void PlaceSoulJuiceTankTapPerch(GameObject tank, LevelSelectDesignerData.DesignerPerch perch,
                                            SoulJuiceTank placed)
    {
        Transform child = tank.transform.Find(SoulJuiceTankTapPerchChild);
        if (perch == null || !perch.enabled)
        {
            if (child != null) Undo.DestroyObjectImmediate(child.gameObject);
            return;
        }

        child = TurretChild(tank.transform, SoulJuiceTankTapPerchChild);
        child.localPosition = Vector3.zero;
        child.localRotation = Quaternion.identity;
        child.localScale    = Vector3.one;
        ApplyPerch(child.gameObject, perch, placed.TapTop);
    }

    /// <summary>
    /// Lays, refills or clears a soul juice tank's intake: from its top hub up to the ring of the
    /// pipe hub it is linked to. Needs both the tank and the pipe's hub; with no link, or a hub
    /// that is gone, the intake is taken away. Built in the tank's own space, so it moves with it.
    /// </summary>
    private void RebuildTankIntake(LevelSelectDesignerData.DesignerPool pool)
    {
        if (HeldByGenerateLock("RebuildTankIntake", pool?.nodeId)) return;
        if (pool == null) return;
        var tank = FindGeneratedPoolTower(pool);
        if (tank == null || tank.GetComponent<SoulJuiceTankBowl>() == null) return;

        Transform existing = tank.Find(SoulJuiceTankIntakeChild);
        PipeMesh.Hub hub = default;
        bool wanted = pool.hasTower && pool.towerKind == LevelSelectDesignerData.TowerKind.SoulJuiceTank &&
                      pool.soulJuiceTank != null &&
                      FindPipeHub(pool.tankHubId, out var pipe, out int node) &&
                      TryPipeHubWorld(pipe, node, out hub);
        if (!wanted)
        {
            if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
            return;
        }

        var     placed = pool.soulJuiceTank.Scaled(pool.towerScale);
        Vector3 face   = tank.InverseTransformPoint(hub.RingFace);
        Vector3 dir    = tank.InverseTransformDirection(hub.ringDir);
        var mesh = SaveGeneratedMesh(tank.name + "_Intake",
                                     placed.BuildIntake(face, dir, hub.ringThickness, StoneShadingForBuild));
        if (mesh == null) return;

        Transform intake = TurretChild(tank, SoulJuiceTankIntakeChild);
        intake.localPosition = Vector3.zero;
        intake.localRotation = Quaternion.identity;
        intake.localScale    = Vector3.one;
        SetTurretPiece(intake.gameObject, mesh, _data.riverMaterial);
    }

    /// <summary>The intake of every soul juice tank linked to a hub, laid again.</summary>
    private void RebuildTankIntakes()
    {
        if (HeldByGenerateLock("RebuildTankIntakes")) return;
        foreach (var pool in _data.pools)
            if (pool != null && !string.IsNullOrEmpty(pool.tankHubId)) RebuildTankIntake(pool);
    }

    /// <summary>The generated tower standing on <paramref name="pool"/>'s island, or null.</summary>
    private Transform FindGeneratedPoolTower(LevelSelectDesignerData.DesignerPool pool)
    {
        string poolName = PoolMeshName(pool);
        var record = FindObjectsOfType<RiverPoolMesh>().FirstOrDefault(r => r.meshAssetName == poolName);
        if (record == null) return null;
        Transform poolRoot = record.transform.parent != null ? record.transform.parent : record.transform;
        return poolRoot.Find(PoolTowerMeshName(pool));
    }

    /// <summary>
    /// Builds a soul fish bowl under <paramref name="parent"/>, base at its origin: the body
    /// (base tiers and column) on the root, a "Bowl" child carrying the bowl, and a "Water" child
    /// of the bowl at the bowl's water surface. The water is a pool's own water, built by the same
    /// builder as a bowl with no island and no rivers, so it looks and moves like the rest. It
    /// sits the bowl's own Water Drop below its rim — the world's Water Level is far deeper than
    /// any bowl. This was the soul juice tank until 2026-10-26; it starts no routes, so it has no
    /// <see cref="SoulJuiceTankBowl"/> and nothing drains it yet.
    ///
    /// <paramref name="reuse"/>, when given, is one built before — its pieces are refilled. Meshes
    /// are saved as <paramref name="name"/>, name_Bowl and name_Water. The caller places the root.
    /// </summary>
    private GameObject PlaceSoulFishBowl(Transform parent, string name, SoulFishBowl placed,
                                         RiverProfile profile, GameObject reuse = null,
                                         SoulFishBowlPreset preset = null)
    {
        var bodyMesh = SaveGeneratedMesh(name,           placed.BuildBody(StoneShadingForBuild), preset);
        var bowlMesh = SaveGeneratedMesh(name + "_Bowl", placed.BuildBowl(_data.WaterSurfaceDrop, StoneShadingForBuild));

        // Fine enough to go round even a small bowl; the pool water's own grid is laid off this.
        float drop  = Mathf.Max(0f, placed.waterDrop);
        float inner = placed.InnerRadius;
        float edge  = Mathf.Min(MeshEdge, 2f * Mathf.PI * inner / 32f);
        var waterMesh = SaveGeneratedMesh(name + "_Water",
            RiverMeshBuilder.BuildPoolWater(profile, drop, inner, 0f, edge, null, placed.BasinDepth));

        if (bodyMesh == null || bowlMesh == null || waterMesh == null) return null;

        GameObject go = reuse;
        if (go == null)
        {
            go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Generate Soul Fish Bowl");
            go.transform.SetParent(parent, false);
        }
        SetTurretPiece(go, bodyMesh, _data.riverMaterial);

        // The bowl mesh is built in the tower's own space, so it sits at the root's origin.
        Transform bowl = TurretChild(go.transform, SoulJuiceTankBowlChild);
        bowl.localPosition = Vector3.zero;
        bowl.localRotation = Quaternion.identity;
        bowl.localScale    = Vector3.one;
        SetTurretPiece(bowl.gameObject, bowlMesh, _data.riverMaterial);

        // The pool water builder works down from a rim at y = 0, so the water's origin is the rim.
        Transform water = TurretChild(bowl, SoulJuiceTankWaterChild);
        water.localPosition = Vector3.up * placed.RimTopY;
        water.localRotation = Quaternion.identity;
        water.localScale    = Vector3.one;
        SetTurretPiece(water.gameObject, waterMesh, _data.waterMaterial);
        SetWaterSorting(water.gameObject, PoolWaterSortingLayer, 0);

        // Deliberately not made sampleable: the boat reads the water under it by raycast, and a
        // bowl held up over the island must never be taken for the river.
        return go;
    }

    /// <summary>
    /// Press E at the tank to release its soul juice: an interact point and a
    /// <see cref="SoulJuiceTankRelease"/> beside it. Added once — the prompt and reach are only
    /// set when the point is first made, so anything tuned on the component survives Generate.
    /// The reach starts past the island's edge, since the boat can only get as near as the water.
    /// The pool's Cinematic, if any, is written onto the release every time.
    /// </summary>
    private static void AddSoulJuiceTankRelease(GameObject tower, float islandRadius, CameraSequencePreset cinematic,
                                                string triggersEvent)
    {
        var point = tower.GetComponent<LevelSelectInteractPoint>();
        if (point == null)
        {
            point = Undo.AddComponent<LevelSelectInteractPoint>(tower);
            point.prompt = "Release the soul juice";
            point.radius = islandRadius + 3f;
        }
        // The pool's Triggers Event is written every time, like its cinematic.
        point.triggersEvent = triggersEvent ?? "";
        EditorUtility.SetDirty(point);

        var release = tower.GetComponent<SoulJuiceTankRelease>();
        if (release == null) release = Undo.AddComponent<SoulJuiceTankRelease>(tower);
        release.cinematic = cinematic;
        EditorUtility.SetDirty(release);
    }

    /// <summary>The pool's generated tower in the scene, or null when it has not been generated.</summary>
    private static GameObject FindPoolTower(LevelSelectDesignerData.DesignerPool pool)
    {
        if (pool == null) return null;
        string poolName = PoolMeshName(pool);
        var record = FindObjectsOfType<RiverPoolMesh>().FirstOrDefault(r => r.meshAssetName == poolName);
        if (record == null) return null;
        Transform poolRoot = record.transform.parent != null ? record.transform.parent : record.transform;
        Transform tower    = poolRoot.Find(PoolTowerMeshName(pool));
        return tower != null ? tower.gameObject : null;
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>A solid dot the size of the orb in the middle of every pool that will get a tower.</summary>
    private void DrawPoolTowers()
    {
        if (Event.current.type != EventType.Repaint) return;

        foreach (var pool in _data.pools)
        {
            if (pool == null || !pool.hasTower) continue;
            if (_data.PoolShapeFor(pool).islandRadius <= LevelSelectDesignerData.PoolTowerMinIsland) continue;

            var node = _data.nodes.Find(n => n.id == pool.nodeId);
            if (node == null) continue;

            // The perch range washed underneath, the same as a spike's. A soul fish bowl has no perch.
            var perch = pool.towerPerch;
            if (pool.towerKind != LevelSelectDesignerData.TowerKind.SoulFishBowl &&
                perch != null && perch.enabled && perch.perchRadius > 0f &&
                LevelSelectDesignerSettings.ShowPerchRadius)
            {
                Handles.color = PerchRadiusColour(pool.nodeId == _selectedPoolNodeId);
                Handles.DrawSolidDisc(WorldToCanvas(node.worldPosition), Vector3.forward,
                                      perch.perchRadius * PerchCanvasScale);
            }

            // A NomKabarTree is drawn as it is seen from above, the same as a freestanding one.
            if (pool.towerKind == LevelSelectDesignerData.TowerKind.NomKabarTree)
            {
                DrawNomKabarTreeShape(node.worldPosition, PlacedNomKabarTree(pool.nomKabarTree, pool.towerScale),
                                      pool.nomKabarTreeTurn, pool.nodeId == _selectedPoolNodeId);
                continue;
            }

            float orb = PoolTowerCanvasRadius(pool);
            Handles.color = Faded(pool.nodeId == _selectedPoolNodeId ? Color.white : LevelSelectDesignerSettings.RiverColour(pool.editorColor));
            Handles.DrawSolidDisc(WorldToCanvas(node.worldPosition), Vector3.forward,
                                  Mathf.Max(2f, orb * _zoom));

            // A soul fish bowl shows its water as a dark fill inside the bowl, so it reads apart from
            // the solid towers at a glance.
            if (pool.towerKind == LevelSelectDesignerData.TowerKind.SoulFishBowl && pool.soulFishBowl != null)
            {
                var placed = pool.soulFishBowl.Scaled(pool.towerScale);
                Handles.color = Faded(new Color(0.05f, 0.1f, 0.2f, 1f));
                Handles.DrawSolidDisc(WorldToCanvas(node.worldPosition), Vector3.forward,
                                      Mathf.Max(1f, placed.WaterRadius * _zoom));
            }
        }
    }

    /// <summary>A solid dot the size of the orb in the middle of every arena with a centre tower.</summary>
    private void DrawArenaCentreTowers()
    {
        if (Event.current.type != EventType.Repaint) return;

        foreach (var arena in _data.arenas)
        {
            if (arena == null || !arena.hasCentreTower || arena.centreTower == null) continue;
            if (_data.nodes.Find(n => n.id == arena.nodeId) == null) continue;

            float orb = arena.centreTower.Scaled(arena.centreTowerScale).orbRadius;
            Handles.color = Faded(arena.nodeId == _selectedArenaNodeId ? Color.white : new Color(0.28f, 0.27f, 0.25f, 1f));
            Handles.DrawSolidDisc(WorldToCanvas(GetTrueArenaCenter(arena)), Vector3.forward,
                                  Mathf.Max(2f, orb * _zoom));
        }
    }
}

#endif
