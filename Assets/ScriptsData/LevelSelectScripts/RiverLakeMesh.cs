using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sits on a generated lake: which lake in the designer data it was built from, its mesh assets,
/// and the rivers that came in when it was built — so it can be rebuilt after an edit without a
/// full Generate. Built in the lake's own space, whose origin is on the rim top.
/// </summary>
public class RiverLakeMesh : MonoBehaviour
{
    public string lakeId;
    public string meshAssetName;
    public string waterMeshAssetName;
    public bool   naturalRun;

    [System.Serializable]
    public class Arrival
    {
        public string  riverName;
        public string  pathId;
        public Vector3 centre;      // lake-local: the middle of the run's last ring
        public Vector3 direction;   // lake-local, flat, into the lake
    }

    public List<Arrival> arrivals = new List<Arrival>();
}
