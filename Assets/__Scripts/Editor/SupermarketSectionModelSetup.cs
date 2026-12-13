using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket.EditorTools
{
    /// <summary>
    /// Builds tier-coloured prefabs for the section upgrade models into the
    /// project's generic asset folders. Safe to rerun; existing assets are
    /// updated rather than duplicated.
    /// </summary>
    public static class SupermarketSectionModelSetup
    {
        const string ModelFolder = "Assets/_Models/SectionModels";
        const string MaterialFolder = "Assets/_Materials/SectionModels";
        const string PrefabFolder = "Assets/_Prefabs/SectionModels";

        private static readonly Color[] TierColors =
        {
            new Color(0.16f, 0.38f, 0.72f),
            new Color(0.18f, 0.55f, 0.36f),
            new Color(0.88f, 0.62f, 0.16f),
            new Color(0.82f, 0.32f, 0.12f),
            new Color(0.48f, 0.28f, 0.68f)
        };

        [MenuItem("Tools/Supermarket Section Models/Generate Prefabs")]
        public static void Generate()
        {
            EnsureFolder(ModelFolder);
            EnsureFolder(MaterialFolder);
            EnsureFolder(PrefabFolder);

            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelFolder });
            int made = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path);
                int level = ParseLevel(file);
                if (level < 1 || level > 5) continue;

                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) continue;

                GameObject instance = PrefabUtility.InstantiatePrefab(model) as GameObject;
                if (instance == null) continue;
                instance.name = file;

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer renderer in renderers)
                {
                    Material[] mats = renderer.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string oldName = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                        string suffix;
                        Color color;

                        if (oldName.Contains("frame"))
                        {
                            suffix = "Frame";
                            color = new Color(0.16f, 0.19f, 0.22f);
                        }
                        else if (oldName.Contains("metal"))
                        {
                            suffix = "Metal";
                            color = new Color(0.48f, 0.52f, 0.55f);
                        }
                        else if (oldName.Contains("dark"))
                        {
                            suffix = "Dark";
                            color = new Color(0.08f, 0.10f, 0.12f);
                        }
                        else if (oldName.Contains("glass"))
                        {
                            suffix = "Glass";
                            color = new Color(0.48f, 0.72f, 0.78f, 0.55f);
                        }
                        else
                        {
                            suffix = "Tier_L" + level;
                            color = TierColors[level - 1];
                        }

                        Material mat = GetOrCreateMaterial(suffix, color, suffix == "Glass");
                        if (mat != null) mats[i] = mat;
                    }
                    renderer.sharedMaterials = mats;
                }

                Bounds combined = new Bounds(instance.transform.position, Vector3.zero);
                bool hasBounds = false;
                foreach (Renderer renderer in renderers)
                {
                    if (!hasBounds)
                    {
                        combined = renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(renderer.bounds);
                    }
                }

                BoxCollider collider = instance.GetComponent<BoxCollider>();
                if (collider == null) collider = instance.AddComponent<BoxCollider>();
                if (hasBounds)
                {
                    collider.center = instance.transform.InverseTransformPoint(combined.center);
                    collider.size = combined.size;
                }

                PrefabUtility.SaveAsPrefabAsset(instance, PrefabFolder + "/" + file + ".prefab");
                Object.DestroyImmediate(instance);
                made++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Generated " + made + " section prefabs in " + PrefabFolder);
        }

        private static Material GetOrCreateMaterial(string suffix, Color color, bool transparent)
        {
            string matPath = MaterialFolder + "/" + suffix + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool isNew = mat == null;

            if (isNew)
            {
                Shader shader = Shader.Find("Standard");
                if (shader == null)
                {
                    Debug.LogError("Standard shader not found. This package targets Built-in Render Pipeline.");
                    return null;
                }
                mat = new Material(shader) { name = suffix };
                AssetDatabase.CreateAsset(mat, matPath);
            }

            mat.color = color;
            if (transparent)
            {
                mat.SetFloat("_Mode", 3f);
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.renderQueue = 3000;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static int ParseLevel(string name)
        {
            int i = name.LastIndexOf("_L");
            int n;
            return i >= 0 && int.TryParse(name.Substring(i + 2), out n) ? n : -1;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string folder = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder);
        }
    }
}
