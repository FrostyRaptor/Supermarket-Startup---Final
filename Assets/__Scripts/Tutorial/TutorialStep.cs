using System;

namespace Supermarket.Tutorial
{
  [Serializable]
  public class TutorialStep
  {
    public string stepId;
    public string title;
    [UnityEngine.TextArea(2, 6)] public string body;
    public string targetKey;
    public TutorialTargetKind targetKind = TutorialTargetKind.None;
    public TutorialCompletionMode completionMode = TutorialCompletionMode.ManualContinue;
    public string completionKey;
    public string prompt;
    public bool showContinue = true;
    public bool autoAdvanceOnComplete = true;
  }
}
