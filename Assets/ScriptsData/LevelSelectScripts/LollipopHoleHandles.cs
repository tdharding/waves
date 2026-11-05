using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Left on a built object carrying lollipop towers from a preset — a pool's, wall node's, rim
/// node's or arena's tower, or the towers merged into an outpost or structure — so the Preset
/// Editor can put hole handles on their orbs: where each tower's base stands, in this object's
/// frame, and the Placement Scale it was built at. The game never reads it.
/// </summary>
public class LollipopHoleHandles : MonoBehaviour
{
    [Tooltip("The lollipop tower preset the towers here were built from.")]
    public LollipopTowerPreset preset;

    [Tooltip("The Placement Scale the towers here were built at.")]
    public float scale = 1f;

    [Tooltip("Where each tower's base stands, in this object's frame.")]
    public List<Vector3> bases = new List<Vector3>();
}
