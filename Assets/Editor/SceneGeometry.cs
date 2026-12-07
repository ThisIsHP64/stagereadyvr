#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Ray queries against the visible geometry of the open scene, for builders that
/// need the floor, walls or ceiling around a spot. The venue models carry almost no
/// colliders, so every mesh gets a temporary one that is removed on dispose.
/// </summary>
public sealed class SceneGeometry : IDisposable
{
    readonly List<Collider> added = new List<Collider>();
    readonly Transform[] ignored;

    /// <param name="ignoreRoots">Objects whose meshes never count, such as the player rig and the listeners.</param>
    public SceneGeometry(IEnumerable<Transform> ignoreRoots)
    {
        ignored = ignoreRoots.Where(t => t != null).ToArray();
        foreach (MeshRenderer renderer in Object.FindObjectsOfType<MeshRenderer>())
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || IsIgnored(renderer.transform)) continue;
            if (renderer.GetComponent<Collider>() != null) continue;
            var collider = renderer.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            added.Add(collider);
        }
        Physics.SyncTransforms();
    }

    /// <summary>The nearest solid surface along the ray, skipping ignored objects and triggers.</summary>
    public bool Cast(Vector3 origin, Vector3 direction, float maxDistance, out RaycastHit hit)
    {
        foreach (RaycastHit h in Physics.RaycastAll(origin, direction.normalized, maxDistance, ~0, QueryTriggerInteraction.Ignore)
                     .OrderBy(h => h.distance))
        {
            if (IsIgnored(h.collider.transform)) continue;
            hit = h;
            return true;
        }
        hit = default;
        return false;
    }

    bool IsIgnored(Transform t) => ignored.Any(root => t == root || t.IsChildOf(root));

    public void Dispose()
    {
        foreach (Collider collider in added)
            if (collider != null) Object.DestroyImmediate(collider);
        added.Clear();
        Physics.SyncTransforms();
    }
}
#endif
