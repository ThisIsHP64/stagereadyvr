using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pairs each full detail audience mesh with a reduced copy made by
/// AudienceMeshBuilder. The full characters are desktop quality, and a full
/// auditorium of them is far beyond what the headset can draw at frame rate,
/// so every listener is switched to the light meshes when it is configured.
/// Bones, weights and materials are untouched; only the geometry is lighter.
/// </summary>
[CreateAssetMenu(menuName = "StageReadyVR/Audience Mesh Library")]
public class AudienceMeshLibrary : ScriptableObject
{
    [Serializable]
    public struct Pair
    {
        public Mesh original;
        public Mesh light;
    }

    [SerializeField] List<Pair> pairs = new List<Pair>();

    Dictionary<Mesh, Mesh> lookup;

    public IReadOnlyList<Pair> Pairs => pairs;

    /// <summary>Replaces the stored pairs. Used by the editor builder.</summary>
    public void SetPairs(IEnumerable<Pair> newPairs)
    {
        pairs = new List<Pair>(newPairs);
        lookup = null;
    }

    /// <summary>The light version of a mesh, or null when it has none.</summary>
    public Mesh LightFor(Mesh original)
    {
        if (original == null) return null;
        if (lookup == null)
        {
            lookup = new Dictionary<Mesh, Mesh>();
            foreach (Pair p in pairs)
                if (p.original != null && p.light != null) lookup[p.original] = p.light;
        }
        return lookup.TryGetValue(original, out Mesh light) ? light : null;
    }

    /// <summary>Switches every skinned mesh under the listener that has a light version. Returns how many were switched.</summary>
    public int Apply(GameObject listener)
    {
        if (listener == null) return 0;
        int swapped = 0;
        foreach (SkinnedMeshRenderer skin in listener.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Mesh light = LightFor(skin.sharedMesh);
            if (light == null) continue;
            skin.sharedMesh = light;
            swapped++;
        }
        return swapped;
    }

    void OnValidate()
    {
        lookup = null;
    }
}
