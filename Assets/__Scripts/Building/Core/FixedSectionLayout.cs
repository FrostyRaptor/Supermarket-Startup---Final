using System;
using System.Collections.Generic;
using Supermarket.Config;
using UnityEngine;

namespace Supermarket.Building
{
    /// <summary>One authored piece of equipment in a fixed section layout.</summary>
    [Serializable]
    public class FixedSectionEquipmentEntry
    {
        public string id;
        public StoreSectionType section;
        public GameObject prefab;
        public Vector3 position;
        public float yaw;
        public string upgradeKey;

        public Quaternion Rotation
        {
            get { return Quaternion.Euler(0f, yaw, 0f); }
        }
    }

    /// <summary>
    /// Authored, non-player-editable layout for the walled store sections.
    /// Entries are spawned once at runtime and tagged with FixedSectionEquipment.
    /// </summary>
    [CreateAssetMenu(menuName = "Supermarket/Store/Fixed Section Layout", fileName = "FixedSectionLayout")]
    public class FixedSectionLayout : ScriptableObject
    {
        public List<FixedSectionEquipmentEntry> entries = new List<FixedSectionEquipmentEntry>();

        public IReadOnlyList<FixedSectionEquipmentEntry> Entries
        {
            get { return entries; }
        }

        public int CountFor(StoreSectionType section)
        {
            if (entries == null) return 0;

            int count = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null && entries[i].section == section) count++;
            }
            return count;
        }
    }
}
