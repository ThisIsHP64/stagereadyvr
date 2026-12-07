#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityMeshSimplifier;

/// <summary>
/// Makes reduced copies of every audience character mesh and records them in
/// the AudienceMeshLibrary that AudienceManager applies to each listener. The
/// source characters are about 51k triangles each, which a full auditorium on
/// the headset cannot afford; the copies keep the rig, weights and materials.
/// Safe to run again, it overwrites its own outputs and keeps their asset ids.
///
/// Menu: StageReadyVR > Build Light Audience Meshes.
/// Batch: Unity -batchmode -nographics -quit -projectPath . -executeMethod AudienceMeshBuilder.Build
/// </summary>
public static class AudienceMeshBuilder
{
    public const string SourceFolder = "Assets/characters";
    public const string OutputFolder = "Assets/characters/Light";
    public const string LibraryPath = OutputFolder + "/AudienceMeshLibrary.asset";

    // parts this small cost little and lose their shape when reduced, so they stay as they are
    public const int KeepBelowTriangles = 2000;

    [MenuItem("StageReadyVR/Build Light Audience Meshes")]
    public static void Build()
    {
        if (!AssetDatabase.IsValidFolder(OutputFolder)) AssetDatabase.CreateFolder(SourceFolder, "Light");

        var pairs = new List<AudienceMeshLibrary.Pair>();
        long before = 0, after = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { SourceFolder }))
        {
            string modelPath = AssetDatabase.GUIDToAssetPath(guid);
            if (!modelPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)) continue;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) continue;

            var done = new HashSet<Mesh>();
            foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh source = skin.sharedMesh;
                if (source == null || !done.Add(source)) continue;

                int triangles = Triangles(source);
                before += triangles;
                float quality = QualityFor(source.name, triangles);
                if (quality >= 1f)
                {
                    after += triangles;
                    continue;
                }

                Mesh light = Simplify(source, quality, IsHair(source.name));
                string outPath = OutputFolder + "/" + Path.GetFileNameWithoutExtension(modelPath) + "_" + Safe(source.name) + ".asset";
                Mesh saved = SaveReplacing(light, outPath);
                after += Triangles(saved);
                Debug.Log($"[AudienceMeshBuilder] {Path.GetFileName(modelPath)} {source.name}: {triangles:N0} to {Triangles(saved):N0}");
                pairs.Add(new AudienceMeshLibrary.Pair { original = source, light = saved });
            }
        }

        var library = AssetDatabase.LoadAssetAtPath<AudienceMeshLibrary>(LibraryPath);
        if (library == null)
        {
            library = ScriptableObject.CreateInstance<AudienceMeshLibrary>();
            AssetDatabase.CreateAsset(library, LibraryPath);
        }
        library.SetPairs(pairs);
        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssets();

        Debug.Log($"[AudienceMeshBuilder] {pairs.Count} light meshes, audience triangles {before:N0} reduced to {after:N0}.");
    }

    /// <summary>The share of triangles to keep for a part, or 1 to leave it unchanged.</summary>
    public static float QualityFor(string meshName, int triangles)
    {
        if (triangles < KeepBelowTriangles) return 1f;
        // hair is dense strands that read the same at a fifth of the detail from the stage
        if (IsHair(meshName)) return 0.2f;
        // a whole character merged into one mesh gets the same overall budget as the split ones
        if (triangles > MergedCharacterTriangles) return 0.2f;
        if ((meshName ?? string.Empty).ToLowerInvariant().Contains("body")) return 0.25f;
        return 0.3f;
    }

    public const int MergedCharacterTriangles = 30000;

    public static bool IsHair(string meshName) => (meshName ?? string.Empty).ToLowerInvariant().Contains("hair");

    public static int Triangles(Mesh mesh)
    {
        long total = 0;
        for (int i = 0; i < mesh.subMeshCount; i++) total += mesh.GetIndexCount(i) / 3;
        return (int)total;
    }

    static Mesh Simplify(Mesh source, float quality, bool hair)
    {
        var simplifier = new MeshSimplifier
        {
            SimplificationOptions = new SimplificationOptions
            {
                // borders and seams kept so clothing edges do not tear open; hair is all
                // card borders, so keeping them would stop it reducing at all
                PreserveBorderEdges = !hair,
                PreserveUVSeamEdges = true,
                PreserveUVFoldoverEdges = true,
                PreserveSurfaceCurvature = false,
                EnableSmartLink = true,
                VertexLinkDistance = double.Epsilon,
                MaxIterationCount = 100,
                Agressiveness = 7.0,
                ManualUVComponentCount = false,
                UVComponentCount = 2
            }
        };
        simplifier.Initialize(source);
        simplifier.SimplifyMesh(quality);
        Mesh light = simplifier.ToMesh();
        light.name = source.name + "_light";
        light.RecalculateBounds();
        return light;
    }

    static Mesh SaveReplacing(Mesh mesh, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        EditorUtility.CopySerialized(mesh, existing);
        existing.name = Path.GetFileNameWithoutExtension(path);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }

    static string Safe(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }
}
#endif
