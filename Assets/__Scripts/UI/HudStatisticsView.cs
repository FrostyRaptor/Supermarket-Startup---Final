using UnityEngine;
using UnityEngine.UI;

namespace Supermarket.UI
{
    /// <summary>Contents of the Statistics tab.</summary>
    public class HudStatisticsView : MonoBehaviour
    {
        public Text[] sectionHeadings;
        public HudRowView[] rows;
        public Text summaryText;
    }
}
