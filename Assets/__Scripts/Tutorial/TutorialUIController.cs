using UnityEngine;

namespace Supermarket.Tutorial
{
  public class TutorialUIController : MonoBehaviour
  {
    /// <summary>Height of the card when it is collapsed to a single title row.</summary>
    public const float MinimizedHeight = 64f;

    public TutorialOverlayView view;
    public TutorialOverlayView viewPrefab;
    public TutorialManager manager;

    bool minimized;
    bool showContinue;
    bool showSkip;
    bool showPrompt;
    TutorialOverlayPlacement expandedPlacement;
    RectTransform currentTarget;

    void Awake()
    {
      if (manager == null) manager = GetComponent<TutorialManager>();
      if (manager == null) manager = FindFirstObjectByType<TutorialManager>();
      ResolveView();
      expandedPlacement = view != null ? view.CapturePlacement() : null;
      Wire();
      Hide();
    }

    /// <summary>
    /// Resolution order:
    /// 1. An explicitly assigned view (scene-authored or otherwise).
    /// 2. A view already present under this host or anywhere in the scene. This
    ///    keeps a hand-placed overlay instance authoritative, so moving it in the
    ///    scene sticks instead of being shadowed by a fresh clone.
    /// 3. A clone of <see cref="viewPrefab"/>. Its card placement is read from
    ///    the prefab's "Window" rect, which is the authored source of truth.
    /// </summary>
    void ResolveView()
    {
      if (view == null) view = GetComponent<TutorialOverlayView>();
      if (view == null) view = GetComponentInChildren<TutorialOverlayView>(true);
      if (view == null) view = FindFirstObjectByType<TutorialOverlayView>(FindObjectsInactive.Include);

      if (view == null && viewPrefab != null)
      {
        TutorialOverlayPlacement placement = viewPrefab.CapturePlacement();
        view = Instantiate(viewPrefab, transform, false);
        view.ApplyPlacement(placement);
      }

      if (view == null)
      {
        Debug.LogError(
          "TutorialUIController has no overlay view. Assign the TutorialOverlay prefab to viewPrefab, " +
          "or place a TutorialOverlayView in the scene.", this);
      }
    }

    void Wire()
    {
      if (view == null) return;
      if (view.continueButton != null)
      {
        view.continueButton.onClick.RemoveAllListeners();
        view.continueButton.onClick.AddListener(OnContinue);
      }
      if (view.skipButton != null)
      {
        view.skipButton.onClick.RemoveAllListeners();
        view.skipButton.onClick.AddListener(OnSkip);
      }
      if (view.minimizeButton != null)
      {
        view.minimizeButton.onClick.RemoveAllListeners();
        view.minimizeButton.onClick.AddListener(() => SetMinimized(true));
      }
      if (view.restoreButton != null)
      {
        view.restoreButton.onClick.RemoveAllListeners();
        view.restoreButton.onClick.AddListener(() => SetMinimized(false));
      }
    }

    /// <summary>
    /// Collapses the card to a single title row ("V") or restores the authored
    /// card size ("/\"). The expanded size is captured from the prefab-authored
    /// card rect the first time the overlay is minimized. Collapsing keeps the
    /// card's bottom edge fixed, so the title row sits at the bottom of where
    /// the expanded card was instead of shrinking up to its top edge.
    /// </summary>
    public void SetMinimized(bool value)
    {
      if (view == null) return;
      if (minimized == value) return;

      if (value) expandedPlacement = view.CapturePlacement();
      minimized = value;

      RectTransform card = view.PlacementRect;
      if (card != null)
      {
        TutorialOverlayPlacement placement = (expandedPlacement ?? view.CapturePlacement()).Clone();
        if (value)
        {
          // Bottom edge = anchoredPosition.y - pivot.y * height (for a
          // point-anchored rect). Keep that edge fixed while shrinking:
          // shift anchoredPosition.y by pivot.y * (newHeight - oldHeight).
          // For the prefab's top pivot (0.5, 1) the collapsed row moves down
          // by the full removed height; a bottom pivot needs no shift.
          float heightDelta = MinimizedHeight - placement.sizeDelta.y;
          if (Mathf.Approximately(placement.anchorMin.y, placement.anchorMax.y))
          {
            placement.anchoredPosition = new Vector2(
              placement.anchoredPosition.x,
              placement.anchoredPosition.y + placement.pivot.y * heightDelta);
          }
          placement.sizeDelta = new Vector2(placement.sizeDelta.x, MinimizedHeight);
        }
        view.ApplyPlacement(placement);
      }

      ApplyMinimizedVisuals();
    }

    void ApplyMinimizedVisuals()
    {
      if (view == null) return;
      bool expanded = !minimized;
      if (view.bodyText != null) view.bodyText.gameObject.SetActive(expanded);
      if (view.stepText != null) view.stepText.gameObject.SetActive(expanded);
      if (view.promptText != null) view.promptText.gameObject.SetActive(expanded && showPrompt);
      if (view.continueButton != null) view.continueButton.gameObject.SetActive(expanded && showContinue);
      if (view.skipButton != null) view.skipButton.gameObject.SetActive(expanded && showSkip);
      if (view.minimizeButton != null) view.minimizeButton.gameObject.SetActive(expanded);
      if (view.restoreButton != null) view.restoreButton.gameObject.SetActive(!expanded);
    }

    public void Show(TutorialDefinition def, TutorialStep step, int stepIndex, int stepCount, bool canSkip)
    {
      if (view == null || view.root == null) return;
      currentTarget = null;
      if (view.highlightRect != null) view.highlightRect.gameObject.SetActive(false);
      view.root.SetActive(true);
      if (view.titleText != null) view.titleText.text = def == null ? "Tutorial" : def.displayName;
      if (view.bodyText != null) view.bodyText.text = step == null ? string.Empty : step.body;
      if (view.stepText != null) view.stepText.text = "Step " + (stepIndex + 1) + " / " + Mathf.Max(1, stepCount);

      string prompt = step == null ? string.Empty : step.prompt;
      if (view.promptText != null) view.promptText.text = prompt;
      showPrompt = !string.IsNullOrEmpty(prompt);
      showContinue = step != null && step.showContinue;
      showSkip = canSkip;
      ApplyMinimizedVisuals();
    }

    public void Hide()
    {
      if (view == null) return;
      currentTarget = null;
      if (view.highlightRect != null) view.highlightRect.gameObject.SetActive(false);
      SetMinimized(false);
      if (view.root != null) view.root.SetActive(false);
    }

    public void SetTarget(TutorialTargetRegistry registry, TutorialStep step)
    {
      currentTarget = null;
      if (view == null || view.highlightRect == null) return;
      if (registry != null && step != null && step.targetKind == TutorialTargetKind.UI && !string.IsNullOrEmpty(step.targetKey))
      {
        currentTarget = registry.ResolveUI(step.targetKey);
      }
      RefreshHighlight();
    }

    void LateUpdate()
    {
      if (currentTarget != null) RefreshHighlight();
    }

    /// <summary>
    /// Shows the highlight only while its target is actually visible. Targets
    /// inside closed panels (e.g. a Store-modal row while the modal is shut)
    /// are inactive in the hierarchy; framing those drew a stray translucent
    /// box at the hidden element's dormant layout position. Re-evaluated every
    /// frame so the highlight appears/disappears/moves with the target instead
    /// of only when the tutorial step changes.
    /// </summary>
    void RefreshHighlight()
    {
      if (view == null || view.highlightRect == null) return;
      if (currentTarget == null || !currentTarget.gameObject.activeInHierarchy)
      {
        if (view.highlightRect.gameObject.activeSelf) view.highlightRect.gameObject.SetActive(false);
        return;
      }
      view.highlightRect.gameObject.SetActive(true);
      view.highlightRect.position = currentTarget.position;
      view.highlightRect.sizeDelta = currentTarget.rect.size + new Vector2(16f, 16f);
    }

    void OnContinue() { if (manager != null) manager.ContinueActive(); }
    void OnSkip() { if (manager != null) manager.SkipActive(); }
  }
}
