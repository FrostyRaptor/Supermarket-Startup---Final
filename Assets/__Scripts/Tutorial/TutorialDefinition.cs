using System.Collections.Generic;
using UnityEngine;

namespace Supermarket.Tutorial
{
  [CreateAssetMenu(menuName = "Supermarket/Tutorial/Tutorial Definition", fileName = "TutorialDefinition")]
  public class TutorialDefinition : ScriptableObject
  {
    public string tutorialId;
    public string displayName;
    public TutorialTriggerType trigger = TutorialTriggerType.Manual;
    public int priority;
    public bool canSkip = true;
    public bool canReplay = false;
    public List<TutorialStep> steps = new List<TutorialStep>();
  }
}
