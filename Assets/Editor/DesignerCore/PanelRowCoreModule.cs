using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Panel rows that fit: when a panel is dragged narrow, a row's buttons and labels move down onto
/// a new line instead of running off the panel's edge.
///
///   using (var row = BeginPanelRow())
///   {
///       row.Label(header, EditorStyles.boldLabel);
///       if (row.Button("Use default", EditorStyles.miniButton, 90)) ...
///   }
///
/// Each thing in the row says how wide it wants to be — <see cref="PanelRow.Button"/> and
/// <see cref="PanelRow.Label"/> work it out from their text, <see cref="PanelRow.Fit"/> goes before
/// anything else drawn in the row (a field, a slider, a toggle) — and goes onto the next line when
/// the line it is on has no room left for it.
///
/// How much room a row has is measured from where it was drawn last time, so a row knows the
/// width of the box it sits in, not just the panel's.
///
/// The left panel's field labels also narrow with the panel (<see cref="PanelLabelWidth"/>), so a
/// field keeps room for its value instead of its label taking the lot.
/// </summary>
public abstract partial class DesignerCore
{
    // What every row measured itself as last time, by its place in the panel.
    readonly Dictionary<int, float> _panelRowRoom = new Dictionary<int, float>();
    int   _panelRowCount;
    float _panelWidthNow = 210f;

    // What a panel's own edges, margins and scroll bar take from its width.
    const float PANEL_ROW_TRIM = 18f;

    // The gap between two things on a row.
    const float PANEL_ROW_GAP = 4f;

    /// <summary>Starts every row count afresh — once per pass, before the panels are drawn.</summary>
    void ResetPanelRows() => _panelRowCount = 0;

    /// <summary>Notes which panel's width the rows drawn next sit in.</summary>
    void SetPanelWidthNow(float width) => _panelWidthNow = width;

    /// <summary>
    /// The field label width a panel this wide leaves room for: the usual 150 while it fits, then
    /// narrowing with the panel so a field's value always has room beside its label.
    /// </summary>
    protected static float PanelLabelWidth(float panelWidth)
    {
        float inner = panelWidth - PANEL_ROW_TRIM - 6f;
        return Mathf.Clamp(inner - 80f, inner * 0.4f, 150f);
    }

    /// <summary>
    /// Starts a row that moves onto a new line rather than run off the panel. End it by disposing
    /// it (a <c>using</c> block). <paramref name="indent"/> starts every line of it that far in.
    /// </summary>
    protected PanelRow BeginPanelRow(float indent = 0f) => new PanelRow(this, _panelRowCount++, indent);

    /// <summary>
    /// <paramref name="indent"/> for the next row while it still leaves <paramref name="need"/>
    /// beside it, else none — so buttons set in under the field labels come out to the panel's
    /// edge once it is too narrow for both.
    /// </summary>
    protected float PanelIndent(float indent, float need)
        => RoomForRow(_panelRowCount) - indent >= need ? indent : 0f;

    /// <summary>A button on a line of its own, its words wrapping onto more lines when the panel is too narrow for them.</summary>
    protected bool PanelButton(GUIContent content, GUIStyle style = null, float height = 0f)
    {
        using (var row = BeginPanelRow()) return row.Button(content, style, 0f, height);
    }

    protected bool PanelButton(string text, GUIStyle style = null, float height = 0f)
        => PanelButton(new GUIContent(text), style, height);

    /// <summary>A label on a line of its own, its words wrapping onto more lines when the panel is too narrow for them.</summary>
    protected void PanelLabel(GUIContent content, GUIStyle style = null)
    {
        using (var row = BeginPanelRow()) row.Label(content, style);
    }

    protected void PanelLabel(string text, GUIStyle style = null) => PanelLabel(new GUIContent(text), style);

    /// <summary>A row of a panel that goes onto further lines when it has no room.</summary>
    protected sealed class PanelRow : IDisposable
    {
        readonly DesignerCore _core;
        readonly int          _index;
        readonly float        _indent;
        readonly float        _room;
        float _used;
        bool  _anyOnLine;
        bool  _measured;

        internal PanelRow(DesignerCore core, int index, float indent)
        {
            _core   = core;
            _index  = index;
            _indent = indent;
            _room   = core.RoomForRow(index);
            StartLine();
        }

        /// <summary>The width this row has to fill, as it was measured last time.</summary>
        public float Room => _room;

        void StartLine()
        {
            Rect line = EditorGUILayout.BeginHorizontal();
            if (!_measured)
            {
                _measured = true;
                if (Event.current.type == EventType.Repaint) _core.MeasuredRow(_index, line.width);
            }
            if (_indent > 0f) GUILayout.Space(_indent);
            _used      = _indent;
            _anyOnLine = false;
        }

        /// <summary>
        /// Makes room for something <paramref name="width"/> wide, going onto a new line when
        /// this one hasn't enough. Call it before drawing anything in the row yourself.
        /// </summary>
        public void Fit(float width)
        {
            width += PANEL_ROW_GAP;
            if (_anyOnLine && _used + width > _room)
            {
                EditorGUILayout.EndHorizontal();
                StartLine();
            }
            _used     += width;
            _anyOnLine = true;
        }

        /// <summary>Makes room for <paramref name="content"/> drawn in <paramref name="style"/>.</summary>
        public void Fit(GUIContent content, GUIStyle style) => Fit(WidthOf(content, style));

        /// <summary>Starts a new line of the row, whatever room is left on this one.</summary>
        public void NewLine()
        {
            if (!_anyOnLine) return;
            EditorGUILayout.EndHorizontal();
            StartLine();
        }

        /// <summary>A button. <paramref name="width"/> 0 = as wide as its text, sharing out any room left.</summary>
        public bool Button(string text, GUIStyle style = null, float width = 0f, float height = 0f)
            => Button(new GUIContent(text), style, width, height);

        public bool Button(GUIContent content, GUIStyle style = null, float width = 0f, float height = 0f)
        {
            width = Narrowed(width);
            style ??= GUI.skin.button;
            float natural = width > 0f ? width : WidthOf(content, style);
            Fit(natural);

            // Wider than a whole line: its words go onto more lines of the button instead.
            if (width <= 0f && natural > LineRoom)
            {
                var wrapped = Wrapped(style);
                float h = Mathf.Max(height > 0f ? height : style.CalcSize(content).y,
                                    wrapped.CalcHeight(content, LineRoom));
                return GUILayout.Button(content, wrapped, GUILayout.MinWidth(0f), GUILayout.Height(h));
            }
            return GUILayout.Button(content, style, Options(width, height));
        }

        /// <summary>
        /// A button taking the rest of its line but <paramref name="reserve"/> (kept for a small
        /// button after it), its words wrapping onto more lines when that isn't room enough.
        /// </summary>
        public bool FillButton(GUIContent content, GUIStyle style = null, float reserve = 0f, float height = 0f)
        {
            style ??= GUI.skin.button;
            float w = FillWidth(WidthOf(content, style), reserve);
            if (WidthOf(content, style) <= w)
                return height > 0f
                    ? GUILayout.Button(content, style, GUILayout.MinWidth(0f), GUILayout.Height(height))
                    : GUILayout.Button(content, style, GUILayout.MinWidth(0f));
            var wrapped = Wrapped(style);
            float h = Mathf.Max(height > 0f ? height : style.CalcSize(content).y, wrapped.CalcHeight(content, w));
            return GUILayout.Button(content, wrapped, GUILayout.MinWidth(0f), GUILayout.Height(h));
        }

        public bool FillButton(string text, GUIStyle style = null, float reserve = 0f, float height = 0f)
            => FillButton(new GUIContent(text), style, reserve, height);

        /// <summary>
        /// A label taking the rest of its line but <paramref name="reserve"/> (kept for a small
        /// button after it), its words wrapping onto more lines when that isn't room enough.
        /// </summary>
        public void FillLabel(GUIContent content, GUIStyle style = null, float reserve = 0f)
        {
            style ??= EditorStyles.label;
            float w = FillWidth(WidthOf(content, style), reserve);
            if (WidthOf(content, style) <= w)
            {
                EditorGUILayout.LabelField(content, style, GUILayout.MinWidth(0f));
                return;
            }
            var wrapped = Wrapped(style);
            EditorGUILayout.LabelField(content, wrapped, GUILayout.MinWidth(0f),
                GUILayout.Height(wrapped.CalcHeight(content, w)));
        }

        public void FillLabel(string text, GUIStyle style = null, float reserve = 0f)
            => FillLabel(new GUIContent(text), style, reserve);

        // How wide a Fill item is: what is left of its line, keeping the reserve — on a new line
        // when this one has hardly anything left.
        float FillWidth(float natural, float reserve)
        {
            float left = _room - _used - PANEL_ROW_GAP - reserve;
            if (_anyOnLine && left < Mathf.Min(natural, 40f))
            {
                NewLine();
                left = _room - _used - PANEL_ROW_GAP - reserve;
            }
            float w = Mathf.Max(20f, left);
            _used     += Mathf.Min(natural, w) + PANEL_ROW_GAP;
            _anyOnLine = true;
            return w;
        }

        /// <summary>A toggle drawn as a button (on = pressed).</summary>
        public bool ToggleButton(bool on, GUIContent content, GUIStyle style = null, float width = 0f, float height = 0f)
        {
            width = Narrowed(width);
            style ??= GUI.skin.button;
            Fit(width > 0f ? width : WidthOf(content, style));
            return GUILayout.Toggle(on, content, style, Options(width, height));
        }

        /// <summary>
        /// A label. <paramref name="width"/> 0 = it asks for its text's width, then stretches over
        /// whatever its line has left (and gives way first when the line is short).
        /// </summary>
        public void Label(string text, GUIStyle style = null, float width = 0f)
            => Label(new GUIContent(text), style, width);

        public void Label(GUIContent content, GUIStyle style = null, float width = 0f)
        {
            width = Narrowed(width);
            style ??= EditorStyles.label;
            float natural = width > 0f ? width : WidthOf(content, style);
            Fit(natural);
            if (width > 0f)
                EditorGUILayout.LabelField(content, style, GUILayout.Width(width));
            else if (natural > LineRoom)   // wider than a whole line: its words wrap
            {
                var wrapped = Wrapped(style);
                EditorGUILayout.LabelField(content, wrapped, GUILayout.MinWidth(0f),
                    GUILayout.Height(wrapped.CalcHeight(content, LineRoom)));
            }
            else
                EditorGUILayout.LabelField(content, style, GUILayout.MinWidth(0f));
        }

        // A fixed width, never wider than a whole line.
        float Narrowed(float width) => width > 0f ? Mathf.Min(width, LineRoom) : width;

        // A line's whole width, less the row's indent.
        float LineRoom => Mathf.Max(20f, _room - _indent - PANEL_ROW_GAP);

        static readonly Dictionary<GUIStyle, GUIStyle> s_wrapped = new Dictionary<GUIStyle, GUIStyle>();

        static GUIStyle Wrapped(GUIStyle style)
        {
            if (!s_wrapped.TryGetValue(style, out var w) || w == null)
                s_wrapped[style] = w = new GUIStyle(style) { wordWrap = true, fixedHeight = 0f, stretchHeight = false };
            return w;
        }

        /// <summary>A ticked-box label, the box on the left.</summary>
        public bool ToggleLeft(GUIContent content, bool on, float width = 0f)
        {
            width = Narrowed(width);
            Fit(width > 0f ? width : WidthOf(content, EditorStyles.label) + 18f);
            return width > 0f
                ? EditorGUILayout.ToggleLeft(content, on, GUILayout.Width(width))
                : EditorGUILayout.ToggleLeft(content, on, GUILayout.MinWidth(0f));
        }

        /// <summary>A fixed gap.</summary>
        public void Space(float width)
        {
            Fit(width);
            GUILayout.Space(width);
        }

        public void Dispose() => EditorGUILayout.EndHorizontal();

        static GUILayoutOption[] Options(float width, float height)
        {
            if (width > 0f && height > 0f) return new[] { GUILayout.Width(width), GUILayout.Height(height) };
            if (width > 0f)                return new[] { GUILayout.Width(width) };
            if (height > 0f)               return new[] { GUILayout.Height(height) };
            return Array.Empty<GUILayoutOption>();
        }

        static float WidthOf(GUIContent content, GUIStyle style)
            => style.CalcSize(content).x + style.margin.horizontal * 0.5f;
    }

    /// <summary>
    /// How much room row <paramref name="index"/> has: what it measured last time, never more than
    /// the panel it is in.
    /// </summary>
    float RoomForRow(int index)
    {
        float panel = _panelWidthNow - PANEL_ROW_TRIM;
        return _panelRowRoom.TryGetValue(index, out float measured) ? Mathf.Min(measured, panel) : panel;
    }

    /// <summary>Keeps a row's measured width for next time, redrawing when it has changed.</summary>
    void MeasuredRow(int index, float width)
    {
        if (width <= 1f) return;
        if (_panelRowRoom.TryGetValue(index, out float was) && Mathf.Abs(was - width) < 0.5f) return;
        _panelRowRoom[index] = width;
        Repaint();
    }
}

#endif
