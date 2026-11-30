using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The bespoke carvings a wall node can carry — one asset holding every one, each under a name,
/// the way the poster library holds the posters.
///
/// Each carving is a normal map with transparency: where the picture is clear the wall is left as
/// it was, tiled grid and all; where it isn't, the carving's relief takes the place of the grid's.
///
/// A wall node remembers the carving's name, not the picture, so the art can be swapped or redrawn
/// here and every wall carrying it changes with no Regenerate.
/// </summary>
[CreateAssetMenu(fileName = "WallCarvingLibrary", menuName = "Level Select/Wall Carving Library")]
public class WallCarvingLibrary : ScriptableObject
{
    /// <summary>One carving: the name it is picked by, and its normal map.</summary>
    [Serializable]
    public class Carving
    {
        [Tooltip("What this carving is called in the wall node's Carving dropdown. Keep it unique.")]
        public string carvingName;

        [Tooltip("The carving's normal map (a PNG with transparency). Its clear parts leave the wall as it " +
                 "was. Kept in the WallCarvings folder, it is imported for you as linear colour with its " +
                 "transparency.")]
        public Texture2D normalMap;
    }

    [Tooltip("Every carving. The order here is the order of the designer's dropdown.")]
    public List<Carving> carvings = new();

    /// <summary>The normal map under a name, or null when there is none — an empty name included.</summary>
    public Texture2D Find(string carvingName)
    {
        if (string.IsNullOrEmpty(carvingName) || carvings == null) return null;

        foreach (var carving in carvings)
            if (carving != null && carving.carvingName == carvingName) return carving.normalMap;

        return null;
    }

    /// <summary>Every name in the asset, in order, for the designer's dropdown.</summary>
    public string[] Names()
    {
        var names = new List<string>();
        if (carvings == null) return names.ToArray();

        foreach (var carving in carvings)
            if (carving != null && !string.IsNullOrEmpty(carving.carvingName)) names.Add(carving.carvingName);

        return names.ToArray();
    }

#if UNITY_EDITOR
    // Art swapped or renamed here shows on every wall at once.
    private void OnValidate()
    {
        foreach (var chunk in FindObjectsByType<WallCarvings>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (chunk != null && chunk.library == this) chunk.Apply();
    }
#endif
}
