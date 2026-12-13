using UnityEngine;
using UnityEngine.UI;

namespace Supermarket.Tutorial
{
  /// <summary>
  /// Serializable copy of the RectTransform values authored on the tutorial
  /// overlay prefab. The overlay lives under a screen-space canvas whose root
  /// RectTransform is driven by Unity, so the card ("Window") rect is the real
  /// placement source. Reading/writing these values at runtime keeps the
  /// instantiated clone, scene-authored instances, and the generated prefab on
  /// the same placement.
  /// </summary>
  [System.Serializable]
  public class TutorialOverlayPlacement
  {
    public Vector2 anchorMin = new Vector2(0.5f, 1f);
    public Vector2 anchorMax = new Vector2(0.5f, 1f);
    public Vector2 pivot = new Vector2(0.5f, 1f);
    public Vector2 anchoredPosition = new Vector2(0f, -830f);
    public Vector2 sizeDelta = new Vector2(900f, 250f);

    public TutorialOverlayPlacement Clone()
    {
      return new TutorialOverlayPlacement
      {
        anchorMin = anchorMin,
        anchorMax = anchorMax,
        pivot = pivot,
        anchoredPosition = anchoredPosition,
        sizeDelta = sizeDelta
      };
    }

    public static TutorialOverlayPlacement FromRect(RectTransform rect)
    {
      if (rect == null) return new TutorialOverlayPlacement();
      return new TutorialOverlayPlacement
      {
        anchorMin = rect.anchorMin,
        anchorMax = rect.anchorMax,
        pivot = rect.pivot,
        anchoredPosition = rect.anchoredPosition,
        sizeDelta = rect.sizeDelta
      };
    }

    public void ApplyTo(RectTransform rect)
    {
      if (rect == null) return;
      rect.anchorMin = anchorMin;
      rect.anchorMax = anchorMax;
      rect.pivot = pivot;
      rect.anchoredPosition = anchoredPosition;
      rect.sizeDelta = sizeDelta;
    }
  }

  public class TutorialOverlayView : MonoBehaviour
  {
    public GameObject root;
    public Text titleText;
    public Text bodyText;
    public Text stepText;
    public Text promptText;
    public Button continueButton;
    public Button skipButton;
    public Button minimizeButton;
    public Button restoreButton;
    public RectTransform highlightRect;

    /// <summary>
    /// RectTransform that carries the authored card placement. This is the
    /// "Window" card inside the overlay prefab, not the screen-space canvas
    /// root (whose rect Unity overwrites every frame).
    /// </summary>
    public RectTransform PlacementRect
    {
      get
      {
        if (root != null)
        {
          RectTransform rect = root.transform as RectTransform;
          if (rect != null) return rect;
        }

        Transform window = transform.Find("Window");
        if (window is RectTransform windowRect) return windowRect;

        return transform as RectTransform;
      }
    }

    /// <summary>Reads the card placement authored on this view.</summary>
    public TutorialOverlayPlacement CapturePlacement()
    {
      return TutorialOverlayPlacement.FromRect(PlacementRect);
    }

    /// <summary>Applies a card placement to this view.</summary>
    public void ApplyPlacement(TutorialOverlayPlacement placement)
    {
      if (placement == null) return;
      placement.ApplyTo(PlacementRect);
    }
  }
}
