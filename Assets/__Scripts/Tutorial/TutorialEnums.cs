using System;

namespace Supermarket.Tutorial
{
  public enum TutorialTriggerType
  {
    Manual = 0,
    SessionStart = 1,
    StoreOpened = 2,
    UpgradesOpened = 3,
    EmployeesOpened = 4,
    SectionUnlocked = 5,
    AlcoholRelevant = 6
  }

  public enum TutorialTargetKind
  {
    None = 0,
    UI = 1,
    World = 2
  }

  public enum TutorialCompletionMode
  {
    ManualContinue = 0,
    EventKey = 1
  }

  [Serializable]
  public class TutorialFlag
  {
    public string key;
    public bool boolValue;
    public int intValue;
  }
}
