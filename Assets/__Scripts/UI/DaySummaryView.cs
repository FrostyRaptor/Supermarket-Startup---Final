using UnityEngine;
using UnityEngine.UI;
using Supermarket.Core;

namespace Supermarket.UI
{
    /// <summary>Display adapter for the authored end-of-day report prefab.</summary>
    public class DaySummaryView : MonoBehaviour
    {
        public Text dayTitle;
        public Text salesText;
        public Text ordersText;
        public Text payrollText;
        public Text profitText;
        public Button continueButton;

        static readonly Color Positive = new Color(0.29f, 0.86f, 0.44f, 1f);
        static readonly Color Negative = new Color(0.88f, 0.31f, 0.26f, 1f);
        static readonly Color Neutral = new Color(0.58f, 0.61f, 0.66f, 1f);

        public static string FormatMoney(float value)
        {
            int amount = Mathf.RoundToInt(Mathf.Abs(value));
            if (value > 0f) return "+$" + amount;
            if (value < 0f) return "-$" + amount;
            return "$0";
        }

        public static Color ValueColor(float value)
        {
            if (value > 0f) return Positive;
            if (value < 0f) return Negative;
            return Neutral;
        }

        public void Apply(DayReport report)
        {
            if (report == null) return;

            if (dayTitle != null) dayTitle.text = "Day " + report.day + " Complete";
            SetRow(salesText, report.sales, ValueColor(report.sales));
            SetRow(ordersText, report.orders, Negative);
            SetRow(payrollText, report.payroll, Negative);
            SetRow(profitText, report.profit, ValueColor(report.profit));
        }

        static void SetRow(Text text, float value, Color color)
        {
            if (text == null) return;
            text.text = FormatMoney(value);
            text.color = color;
        }
    }
}
