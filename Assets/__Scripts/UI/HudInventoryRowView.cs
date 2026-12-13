using UnityEngine;
using UnityEngine.UI;

namespace Supermarket.UI
{
    /// <summary>Display adapter for one inventory row.</summary>
    public class HudInventoryRowView : MonoBehaviour
    {
        public Text nameText;
        public Text storageText;
        public Text shelfText;
        public Text totalText;
        public Image background;
    }
}
