using System;
using System.IO;
using System.Text;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Store;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Supermarket.EditorTools
{
    /// <summary>
    /// Rebuilds the two runtime layout assets from the master JSON and wires a
    /// runtime spawner into the open scene. Safe to rerun.
    /// </summary>
    public static class FixedSectionLayoutSetup
    {
        const string MasterLayoutPath = "Assets/_Config/DefaultBuildLayout_WithFixedSections.json";
        const string PlayerLayoutPath = "Assets/Resources/DefaultBuildLayout.json";
        const string AssetFolder = "Assets/_ScriptableObjects/Store";
        const string AssetPath = AssetFolder + "/FixedSectionLayout.asset";
        const string SectionModels = "Assets/_Prefabs/SectionModels/";
        const string TierMaterials = "Assets/_Materials/SectionModels/";
        const string Placeables = "Assets/_Prefabs/Placeables/";

        [MenuItem("Tools/Supermarket Store/Generate Fixed Section Layout")]
        public static void Generate()
        {
            EnsureFolder(AssetFolder);

            TextAsset masterAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(MasterLayoutPath);
            if (masterAsset == null || string.IsNullOrEmpty(masterAsset.text))
            {
                Debug.LogError("FixedSectionLayoutSetup: missing master layout at " + MasterLayoutPath);
                return;
            }

            DefaultBuildLayoutFile master;
            try
            {
                master = JsonUtility.FromJson<DefaultBuildLayoutFile>(masterAsset.text);
            }
            catch (Exception e)
            {
                Debug.LogError("FixedSectionLayoutSetup: could not parse master layout: " + e.Message);
                return;
            }

            if (master == null || master.items == null)
            {
                Debug.LogError("FixedSectionLayoutSetup: master layout is empty or malformed.");
                return;
            }

            FixedSectionLayout layout = AssetDatabase.LoadAssetAtPath<FixedSectionLayout>(AssetPath);
            if (layout == null)
            {
                layout = ScriptableObject.CreateInstance<FixedSectionLayout>();
                AssetDatabase.CreateAsset(layout, AssetPath);
            }

            layout.entries.Clear();

            BuildGrid grid = UnityEngine.Object.FindFirstObjectByType<BuildGrid>();
            int invalid = 0;

            if (!ReadMasterLayout(master, layout, grid, ref invalid)) return;

            WritePlayerLayout(SerializePlayerLayout(master));

            EditorUtility.SetDirty(layout);
            AssetDatabase.SaveAssets();
            WireScene(layout);

            Debug.Log(string.Format(
                "Generated fixed section layout with {0} entries and player layout from {1} ({2} invalid rows).",
                layout.entries.Count, MasterLayoutPath, invalid));
        }

        static bool ReadMasterLayout(
            DefaultBuildLayoutFile master,
            FixedSectionLayout layout,
            BuildGrid grid,
            ref int invalid)
        {
            for (int i = 0; i < master.items.Count; i++)
            {
                DefaultBuildLayoutItem item = master.items[i];
                if (!DefaultBuildLayoutFixedRows.IsFixed(item)) continue;

                GameObject prefab = LoadPrefab(item.prefabId);
                StoreSectionType section;
                string upgradeKey;
                if (prefab == null || !TryMapCategory(item.category, out section, out upgradeKey))
                {
                    invalid++;
                    Debug.LogWarning(string.Format(
                        "FixedSectionLayoutSetup: skipped row '{0}' (prefab '{1}', category '{2}').",
                        item.id, item.prefabId, item.category));
                    continue;
                }

                if (item.gridOrigin == null || item.size == null)
                {
                    invalid++;
                    continue;
                }

                layout.entries.Add(new FixedSectionEquipmentEntry
                {
                    id = item.id,
                    section = section,
                    prefab = prefab,
                    position = FootprintCenter(grid, item.gridOrigin.x, item.gridOrigin.z,
                        item.size.width, item.size.depth),
                    yaw = item.rotation,
                    upgradeKey = upgradeKey
                });
            }

            return true;
        }

        static string SerializePlayerLayout(DefaultBuildLayoutFile master)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"version\": ").Append(master.version).Append(",\n");
            sb.Append("  \"scene\": ").Append(Quote(master.scene)).Append(",\n");
            sb.Append("  \"gridSize\": {\n");
            sb.Append("    \"width\": ").Append(master.gridSize != null ? master.gridSize.width : 0).Append(",\n");
            sb.Append("    \"height\": ").Append(master.gridSize != null ? master.gridSize.height : 0).Append("\n");
            sb.Append("  },\n");
            sb.Append("  \"items\": [\n");

            int written = 0;
            for (int i = 0; i < master.items.Count; i++)
            {
                DefaultBuildLayoutItem item = master.items[i];
                if (DefaultBuildLayoutFixedRows.IsFixed(item)) continue;
                if (item.gridOrigin == null || item.size == null) continue;

                if (written++ > 0) sb.Append(",\n");
                sb.Append("    {\n");
                sb.Append("      \"id\": ").Append(Quote(item.id)).Append(",\n");
                sb.Append("      \"prefabId\": ").Append(Quote(item.prefabId)).Append(",\n");
                sb.Append("      \"category\": ").Append(Quote(item.category)).Append(",\n");
                sb.Append("      \"gridOrigin\": {\n");
                sb.Append("        \"x\": ").Append(item.gridOrigin.x).Append(",\n");
                sb.Append("        \"z\": ").Append(item.gridOrigin.z).Append("\n");
                sb.Append("      },\n");
                sb.Append("      \"size\": {\n");
                sb.Append("        \"width\": ").Append(item.size.width).Append(",\n");
                sb.Append("        \"depth\": ").Append(item.size.depth).Append("\n");
                sb.Append("      },\n");
                sb.Append("      \"rotation\": ").Append(item.rotation).Append("\n");
                sb.Append("    }");
            }

            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        static string Quote(string value)
        {
            if (value == null) return "\"\"";

            StringBuilder sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        static void WritePlayerLayout(string json)
        {
            TextAsset existing = AssetDatabase.LoadAssetAtPath<TextAsset>(PlayerLayoutPath);
            if (existing != null && string.Equals(existing.text, json, StringComparison.Ordinal)) return;

            File.WriteAllText(PlayerLayoutPath, json);
            AssetDatabase.ImportAsset(PlayerLayoutPath, ImportAssetOptions.ForceUpdate);
        }

        static GameObject LoadPrefab(string prefabId)
        {
            switch (prefabId)
            {
                case "storage_tall_shelf_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Storage_Tall_Shelf_L1.prefab");
                case "butcher_storage_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Butcher_Storage_L1.prefab");
                case "butcher_equipment_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Butcher_Equipment_L1.prefab");
                case "bakery_storage_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Bakery_Storage_L1.prefab");
                case "bakery_equipment_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Bakery_Equipment_L1.prefab");
                case "deli_storage_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Deli_Storage_L1.prefab");
                case "deli_equipment_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Deli_Equipment_L1.prefab");
                case "alcohol_shelf_l1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(SectionModels + "Alcohol_Shelf_L1.prefab");
                case "alcohol_shelf_1x1":
                    return AssetDatabase.LoadAssetAtPath<GameObject>(Placeables + "Alcohol_Shelf_1x1.prefab");
                default:
                    return null;
            }
        }

        static bool TryMapCategory(
            string category,
            out StoreSectionType section,
            out string upgradeKey)
        {
            switch (category)
            {
                case "bakery_storage":
                    section = StoreSectionType.Bakery;
                    upgradeKey = UpgradeSystem.BakeryStorageKey;
                    return true;
                case "bakery_equipment":
                    section = StoreSectionType.Bakery;
                    upgradeKey = UpgradeSystem.BakeryKey;
                    return true;
                case "butcher_storage":
                    section = StoreSectionType.Butcher;
                    upgradeKey = UpgradeSystem.ButcherStorageKey;
                    return true;
                case "butcher_equipment":
                    section = StoreSectionType.Butcher;
                    upgradeKey = UpgradeSystem.ButcherKey;
                    return true;
                case "deli_storage":
                    section = StoreSectionType.Deli;
                    upgradeKey = UpgradeSystem.DeliStorageKey;
                    return true;
                case "deli_equipment":
                    section = StoreSectionType.Deli;
                    upgradeKey = UpgradeSystem.DeliKey;
                    return true;
                case "storage":
                    section = StoreSectionType.Storage;
                    upgradeKey = UpgradeSystem.StorageShelfKeyPrefix + "0";
                    return true;
                case "alcohol_storage":
                case "alcohol":
                    section = StoreSectionType.Alcohol;
                    upgradeKey = UpgradeSystem.AlcoholStorageKey;
                    return true;
                default:
                    section = StoreSectionType.General;
                    upgradeKey = string.Empty;
                    return false;
            }
        }

        static Vector3 FootprintCenter(BuildGrid grid, int cellX, int cellZ, int width, int depth)
        {
            Vector3 origin = grid != null ? grid.Origin : new Vector3(-8f, 0.75f, -8f);
            float cell = grid != null ? grid.CellSize : 1f;

            return new Vector3(
                origin.x + (cellX + width * 0.5f) * cell,
                origin.y,
                origin.z + (cellZ + depth * 0.5f) * cell);
        }

        static void WireScene(FixedSectionLayout layout)
        {
            FixedSectionLayoutSpawner spawner = UnityEngine.Object.FindFirstObjectByType<FixedSectionLayoutSpawner>();
            if (spawner == null)
            {
                GameObject host = new GameObject("FixedSectionLayouts");
                GameObject store = GameObject.Find("Store");
                if (store != null) host.transform.SetParent(store.transform, false);
                spawner = host.AddComponent<FixedSectionLayoutSpawner>();
            }

            spawner.layout = layout;
            if (spawner.grid == null) spawner.grid = UnityEngine.Object.FindFirstObjectByType<BuildGrid>();
            if (spawner.upgrades == null) spawner.upgrades = UnityEngine.Object.FindFirstObjectByType<UpgradeSystem>();
            spawner.levelMaterials = LoadTierMaterials();
            spawner.spawnOnAwake = true;

            EditorUtility.SetDirty(spawner);
            EditorSceneManager.MarkSceneDirty(spawner.gameObject.scene);
        }

        static Material[] LoadTierMaterials()
        {
            Material[] materials = new Material[UpgradeProfile.MaxLevel];
            for (int i = 0; i < materials.Length; i++)
            {
                string path = TierMaterials + "Tier_L" + (i + 1) + ".mat";
                materials[i] = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (materials[i] == null) Debug.LogError("FixedSectionLayoutSetup: missing tier material " + path);
            }
            return materials;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string folder = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder);
        }
    }
}