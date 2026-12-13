using System;
using System.Collections.Generic;
using Supermarket.Store;
using UnityEngine;

namespace Supermarket.Building
{
    /// <summary>
    /// Spawns the authored fixed-section layout into the running scene. Every
    /// spawned instance is marked so the build controller will never treat it
    /// as sellable player furniture, and its tier material follows the current
    /// upgrade level.
    /// </summary>
    public class FixedSectionLayoutSpawner : MonoBehaviour
    {
        public FixedSectionLayout layout;
        public BuildGrid grid;
        public Transform equipmentRoot;
        public bool spawnOnAwake = true;

        [Header("Upgrade visuals")]
        [Tooltip("Optional. Defaults to the UpgradeSystem in the scene.")]
        public UpgradeSystem upgrades;

        [Tooltip("Level 1 through level 5 materials from Assets/_Materials/SectionModels.")]
        public Material[] levelMaterials = new Material[5];

        readonly List<GameObject> _spawned = new List<GameObject>();
        readonly List<SpawnedVisual> _visuals = new List<SpawnedVisual>();
        bool _subscribed;

        class SpawnedVisual
        {
            public GameObject gameObject;
            public string upgradeKey;
            public Renderer[] renderers;
            // Captured once at spawn so re-applies don't re-read sharedMaterials
            // (which allocates) or re-test material names per renderer/slot.
            public Material[][] sourceMaterials;
            public bool[][] upgradeableSlots;
            public int appliedLevel = -1;
        }

        public IReadOnlyList<GameObject> Spawned
        {
            get { return _spawned; }
        }

        void Awake()
        {
            if (upgrades == null) upgrades = FindFirstObjectByType<UpgradeSystem>();
            if (spawnOnAwake) Spawn();
            Subscribe();
        }

        void OnDestroy()
        {
            Unsubscribe();
        }

        public void Spawn()
        {
            Clear();
            Subscribe();
            if (layout == null || layout.entries == null) return;

            Transform root = equipmentRoot != null ? equipmentRoot : transform;
            float floorY = grid != null ? grid.Origin.y : 0.75f;

            for (int i = 0; i < layout.entries.Count; i++)
            {
                FixedSectionEquipmentEntry entry = layout.entries[i];
                if (entry == null || entry.prefab == null) continue;

                Vector3 position = entry.position;
                position.y = floorY;

                GameObject instance = Instantiate(entry.prefab, position, entry.Rotation, root);
                instance.name = "Fixed_" + entry.id;
                FixedSectionEquipment.Mark(instance, entry.section, entry.id, entry.upgradeKey);
                DisableColliders(instance);

                _spawned.Add(instance);
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                SpawnedVisual visual = new SpawnedVisual
                {
                    gameObject = instance,
                    upgradeKey = NormalizeUpgradeKey(entry.upgradeKey),
                    renderers = renderers,
                    sourceMaterials = new Material[renderers.Length][],
                    upgradeableSlots = new bool[renderers.Length][]
                };
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] mats = renderers[r].sharedMaterials;
                    visual.sourceMaterials[r] = mats;
                    bool[] slots = new bool[mats.Length];
                    for (int s = 0; s < mats.Length; s++) slots[s] = IsUpgradeableMaterial(mats[s]);
                    visual.upgradeableSlots[r] = slots;
                }
                _visuals.Add(visual);
            }

            ApplyUpgradeMaterials();
        }

        public void Clear()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] == null) continue;
                if (Application.isPlaying) Destroy(_spawned[i]);
                else DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
            _visuals.Clear();
        }

        /// <summary>
        /// The HUD exposes one "Storage Shelves Upgrade" row, so every authored
        /// storage shelf follows that shared level regardless of its layout id.
        /// </summary>
        public static string NormalizeUpgradeKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            return key.StartsWith(UpgradeSystem.StorageShelfKeyPrefix, StringComparison.Ordinal)
                ? UpgradeSystem.StorageShelfKeyPrefix + "0"
                : key;
        }

        void Subscribe()
        {
            if (_subscribed || upgrades == null) return;
            upgrades.Changed += OnUpgradesChanged;
            _subscribed = true;
        }

        void Unsubscribe()
        {
            if (!_subscribed || upgrades == null) return;
            upgrades.Changed -= OnUpgradesChanged;
            _subscribed = false;
        }

        void OnUpgradesChanged()
        {
            ApplyUpgradeMaterials();
        }

        void ApplyUpgradeMaterials()
        {
            if (upgrades == null || levelMaterials == null || levelMaterials.Length == 0) return;

            for (int i = 0; i < _visuals.Count; i++)
            {
                SpawnedVisual visual = _visuals[i];
                if (visual == null || string.IsNullOrEmpty(visual.upgradeKey)) continue;

                int level = upgrades.GetLevel(visual.upgradeKey);
                // Changed fires for every fixture registration during loads;
                // only visuals whose level actually changed need new materials.
                if (level == visual.appliedLevel) continue;

                Material material = LevelMaterial(level);
                if (material == null) continue;

                ApplyMaterial(visual, material);
                visual.appliedLevel = level;
            }
        }

        Material LevelMaterial(int level)
        {
            if (levelMaterials == null || levelMaterials.Length == 0) return null;
            int index = Mathf.Clamp(level, 1, levelMaterials.Length) - 1;
            return levelMaterials[index];
        }

        static void ApplyMaterial(SpawnedVisual visual, Material material)
        {
            if (visual == null || visual.renderers == null || material == null) return;

            for (int i = 0; i < visual.renderers.Length; i++)
            {
                Renderer renderer = visual.renderers[i];
                if (renderer == null) continue;

                Material[] source = visual.sourceMaterials != null && i < visual.sourceMaterials.Length
                    ? visual.sourceMaterials[i]
                    : renderer.sharedMaterials;
                bool[] slots = visual.upgradeableSlots != null && i < visual.upgradeableSlots.Length
                    ? visual.upgradeableSlots[i]
                    : null;

                Material[] materials = new Material[source.Length];
                bool changed = false;
                for (int slot = 0; slot < source.Length; slot++)
                {
                    bool upgradeable = slots != null && slot < slots.Length ? slots[slot] : IsUpgradeableMaterial(source[slot]);
                    materials[slot] = upgradeable ? material : source[slot];
                    if (upgradeable) changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        /// <summary>
        /// SectionModels puts the tier material on a thin trim strip for some
        /// fixtures (notably Butcher and Deli). Swap the dominant frame and metal
        /// surfaces too so the purchased level is clearly visible in the store.
        /// Glass and dark accents stay intact for readability.
        /// </summary>
        static bool IsUpgradeableMaterial(Material material)
        {
            if (material == null) return false;
            string name = material.name;
            return name.StartsWith("Tier_L", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Frame", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Metal", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Fixed equipment is decorative from the player's point of view. Removing
        /// its colliders avoids hundreds of unnecessary physics/build-raycast hits.
        /// </summary>
        static void DisableColliders(GameObject instance)
        {
            Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
        }
    }
}
