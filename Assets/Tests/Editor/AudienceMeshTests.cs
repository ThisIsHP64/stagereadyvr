using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace StageReadyVR.Import.Tests
{
    /// <summary>
    /// The audience must use the reduced meshes on the headset, so every large
    /// character part needs a light copy that is still a valid skinned mesh.
    /// The library lives in Assembly-CSharp, so it is reached by reflection.
    /// </summary>
    public class AudienceMeshTests
    {
        const string LibraryPath = "Assets/characters/Light/AudienceMeshLibrary.asset";
        const string CharactersFolder = "Assets/characters";
        const int KeepBelowTriangles = 2000;

        static int Triangles(Mesh mesh)
        {
            long total = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) total += mesh.GetIndexCount(i) / 3;
            return (int)total;
        }

        static ScriptableObject Library()
        {
            var library = AssetDatabase.LoadMainAssetAtPath(LibraryPath) as ScriptableObject;
            Assert.IsNotNull(library, LibraryPath + " is missing, run StageReadyVR > Build Light Audience Meshes.");
            return library;
        }

        static Dictionary<Mesh, Mesh> Pairs(ScriptableObject library)
        {
            var map = new Dictionary<Mesh, Mesh>();
            SerializedProperty pairs = new SerializedObject(library).FindProperty("pairs");
            for (int i = 0; i < pairs.arraySize; i++)
            {
                SerializedProperty pair = pairs.GetArrayElementAtIndex(i);
                var original = pair.FindPropertyRelative("original").objectReferenceValue as Mesh;
                var light = pair.FindPropertyRelative("light").objectReferenceValue as Mesh;
                if (original != null) map[original] = light;
            }
            return map;
        }

        static IEnumerable<GameObject> Characters()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { CharactersFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    yield return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
        }

        [Test]
        public void EveryLargePartHasAValidLightCopy()
        {
            Dictionary<Mesh, Mesh> pairs = Pairs(Library());
            int checkedParts = 0;
            foreach (GameObject character in Characters())
            {
                foreach (SkinnedMeshRenderer skin in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Mesh source = skin.sharedMesh;
                    if (source == null || Triangles(source) < KeepBelowTriangles) continue;
                    checkedParts++;

                    Assert.IsTrue(pairs.TryGetValue(source, out Mesh light) && light != null,
                        character.name + " " + source.name + " has no light mesh");
                    Assert.Less(Triangles(light), Triangles(source) * 0.5f, source.name + " was barely reduced");
                    Assert.Greater(Triangles(light), 0, source.name + " was reduced to nothing");
                    Assert.AreEqual(source.subMeshCount, light.subMeshCount, source.name + " lost a material slot");
                    Assert.AreEqual(source.bindposes.Length, light.bindposes.Length, source.name + " lost its bind poses");
                    Assert.AreEqual(light.vertexCount, light.boneWeights.Length, source.name + " has vertices without bone weights");
                    Assert.IsTrue(light.boneWeights.All(w => w.boneIndex0 < light.bindposes.Length),
                        source.name + " weights a bone that does not exist");
                    Assert.IsTrue(light.uv.Length == light.vertexCount, source.name + " lost its texture coordinates");
                }
            }
            Assert.Greater(checkedParts, 0, "no audience characters were found");
        }

        [Test]
        public void AFullCharacterIsUnderTwentyThousandTriangles()
        {
            Dictionary<Mesh, Mesh> pairs = Pairs(Library());
            foreach (GameObject character in Characters())
            {
                int total = character.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(s => s.sharedMesh != null)
                    .Sum(s => pairs.TryGetValue(s.sharedMesh, out Mesh light) && light != null ? Triangles(light) : Triangles(s.sharedMesh));
                Assert.Less(total, 20000, character.name + " is still too heavy for a full auditorium");
            }
        }

        [Test]
        public void ApplySwapsTheMeshesOfAListener()
        {
            ScriptableObject library = Library();
            MethodInfo apply = library.GetType().GetMethod("Apply", new[] { typeof(GameObject) });
            Assert.IsNotNull(apply, "AudienceMeshLibrary.Apply not found");

            GameObject character = Characters().First();
            var listener = (GameObject)Object.Instantiate(character);
            try
            {
                SkinnedMeshRenderer[] skins = listener.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Mesh[] before = skins.Select(s => s.sharedMesh).ToArray();
                Transform[][] bones = skins.Select(s => s.bones).ToArray();

                int swapped = (int)apply.Invoke(library, new object[] { listener });
                Assert.Greater(swapped, 0);

                Dictionary<Mesh, Mesh> pairs = Pairs(library);
                for (int i = 0; i < skins.Length; i++)
                {
                    Mesh expected = pairs.TryGetValue(before[i], out Mesh light) && light != null ? light : before[i];
                    Assert.AreSame(expected, skins[i].sharedMesh, skins[i].name);
                    CollectionAssert.AreEqual(bones[i], skins[i].bones, skins[i].name + " lost its bones");
                }

                Assert.AreEqual(0, (int)apply.Invoke(library, new object[] { listener }), "a second pass has nothing left to swap");
                Assert.AreEqual(0, (int)apply.Invoke(library, new object[] { null }));
            }
            finally
            {
                Object.DestroyImmediate(listener);
            }
        }
    }
}
