using UnityEngine;

/// <summary>
/// A saved set of Procedural Generation > Complexity counts, kept to come back to. A designer's
/// counts are never linked to one: Load copies a preset's counts in, Save or Save as New copies them out.
/// Lives in Assets/ScriptsData/DataScripts/ComplexityPresets.
/// </summary>
public class ComplexityPreset : ScriptableObject
{
    [Tooltip("True when saved from Level Select, which also keeps Edge Length and Tile Subdivisions " +
             "here. An interior's preset leaves Level Select's two alone when loaded there.")]
    public bool hasLevelSelectRows;

    [Tooltip("Level Select's Edge Length (across) — its rivers' splineInstantiateSpacing.")]
    [Min(0.01f)] public float edgeLength = 0.5f;

    [Tooltip("Level Select's landscape Tile Subdivisions.")]
    [Range(1, 100)] public int landscapeTileSubdivisions = 20;

    public GeneratedMeshComplexity complexity = new GeneratedMeshComplexity();
}
