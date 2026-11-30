using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Pipe Connector sockets on whatever was built here — a lollipop on its own, or an outpost or
/// structure with its lollipops built into it. Put on by the designer each time it builds them,
/// so a pipe's end node linked to a socket (its <c>socketKey</c>) can find where the socket's
/// mouth is now and which way it faces, wherever the lollipop stands and however it is turned.
/// Only for the designer: nothing reads it in play.
/// </summary>
public class PipeSockets : MonoBehaviour
{
    [Serializable]
    public class Socket
    {
        [Tooltip("What a pipe's end node links to: the lollipop's built name, which lollipop on it, and which connector.")]
        public string key;

        [Tooltip("What the Socket drop down calls it.")]
        public string label;

        [Tooltip("The middle of the socket's open end, in this object's own space.")]
        public Vector3 mouth;

        [Tooltip("The way the socket faces out, in this object's own space.")]
        public Vector3 facing;

        [Tooltip("The socket's radius, out to its outside.")]
        public float radius;
    }

    public List<Socket> sockets = new List<Socket>();

    /// <summary>Socket <paramref name="key"/>'s mouth and facing in the world, if it is here.</summary>
    public bool TryWorld(string key, out Vector3 mouth, out Vector3 facing, out float radius)
    {
        mouth = facing = default; radius = 0f;
        if (sockets == null) return false;
        foreach (var s in sockets)
        {
            if (s == null || s.key != key) continue;
            mouth  = transform.TransformPoint(s.mouth);
            facing = transform.TransformDirection(s.facing).normalized;
            radius = s.radius * transform.lossyScale.x;
            return true;
        }
        return false;
    }
}
