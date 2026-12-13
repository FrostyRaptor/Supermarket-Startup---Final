using UnityEngine;
using UnityEngine.UI;

namespace Supermarket.UI
{
    /// <summary>Display adapter for the authored game-over prompt.</summary>
    public class GameOverView : MonoBehaviour
    {
        public Text titleText;
        public Text messageText;
        public Text balanceText;
        public Button newGameButton;

        public void Apply(int balance)
        {
            if (titleText != null) titleText.text = "Game Over";
            if (messageText != null)
                messageText.text = "Your store has gone into debt. Start a new game to try again.";
            if (balanceText != null)
                balanceText.text = "Final balance: -$" + Mathf.Abs(Mathf.Min(0, balance)).ToString("N0");
        }
    }
}
