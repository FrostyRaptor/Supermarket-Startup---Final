using UnityEngine;
using UnityEngine.UI;

namespace Supermarket.UI
{
    /// <summary>Display adapter for the authored task panel prefab.</summary>
    public class HudTasksView : MonoBehaviour
    {
        public Text headingText;
        public RectTransform listContainer;
        public GameObject rowTemplate;
    }
}
