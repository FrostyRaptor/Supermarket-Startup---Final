using Supermarket.Config;
using UnityEngine;

namespace Supermarket.Building
{
    /// <summary>
    /// Marker for equipment spawned from a fixed section layout. The build
    /// controller refuses to sell/remove anything carrying this marker.
    /// </summary>
    public class FixedSectionEquipment : MonoBehaviour
    {
        public StoreSectionType section;
        public string layoutId;
        public string upgradeKey;
        public bool locked = true;

        public bool CanSell { get { return !locked; } }

        /// <summary>Finds a marker on the object, its children, or any parent.</summary>
        public static FixedSectionEquipment Find(GameObject gameObject)
        {
            if (gameObject == null) return null;

            FixedSectionEquipment[] markers = gameObject.GetComponentsInChildren<FixedSectionEquipment>(true);
            if (markers.Length > 0) return markers[0];

            Transform parent = gameObject.transform.parent;
            while (parent != null)
            {
                FixedSectionEquipment marker = parent.GetComponent<FixedSectionEquipment>();
                if (marker != null) return marker;
                parent = parent.parent;
            }

            return null;
        }

        /// <summary>Marks an instance as locked-down section equipment.</summary>
        public static FixedSectionEquipment Mark(
            GameObject gameObject,
            StoreSectionType section,
            string layoutId,
            string upgradeKey)
        {
            if (gameObject == null) return null;

            FixedSectionEquipment marker = gameObject.GetComponent<FixedSectionEquipment>();
            if (marker == null) marker = gameObject.AddComponent<FixedSectionEquipment>();

            marker.section = section;
            marker.layoutId = layoutId;
            marker.upgradeKey = upgradeKey;
            marker.locked = true;
            return marker;
        }
    }
}
