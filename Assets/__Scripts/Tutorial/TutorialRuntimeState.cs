using System;
using System.Collections.Generic;

namespace Supermarket.Tutorial
{
  [Serializable]
  public class TutorialRuntimeState
  {
    public bool tutorialsEnabled = true;
    public List<string> completedIds = new List<string>();
    public List<string> skippedIds = new List<string>();
    public string activeId = string.Empty;
    public int activeStepIndex;
    public List<TutorialFlag> flags = new List<TutorialFlag>();

    public bool IsCompleted(string id) { return Contains(completedIds, id); }
    public bool IsSkipped(string id) { return Contains(skippedIds, id); }
    public bool IsDone(string id) { return IsCompleted(id) || IsSkipped(id); }

    public void MarkCompleted(string id)
    {
      if (string.IsNullOrEmpty(id)) return;
      if (!Contains(completedIds, id)) completedIds.Add(id);
      Remove(skippedIds, id);
      if (activeId == id) { activeId = string.Empty; activeStepIndex = 0; }
    }

    public void MarkSkipped(string id)
    {
      if (string.IsNullOrEmpty(id)) return;
      if (!Contains(skippedIds, id)) skippedIds.Add(id);
      Remove(completedIds, id);
      if (activeId == id) { activeId = string.Empty; activeStepIndex = 0; }
    }

    public bool GetBool(string key, bool defaultValue = false)
    {
      TutorialFlag flag = FindFlag(key);
      return flag == null ? defaultValue : flag.boolValue;
    }

    public void SetBool(string key, bool value)
    {
      TutorialFlag flag = FindFlag(key);
      if (flag == null) { flag = new TutorialFlag { key = key }; flags.Add(flag); }
      flag.boolValue = value;
    }

    public int GetInt(string key, int defaultValue = 0)
    {
      TutorialFlag flag = FindFlag(key);
      return flag == null ? defaultValue : flag.intValue;
    }

    public void SetInt(string key, int value)
    {
      TutorialFlag flag = FindFlag(key);
      if (flag == null) { flag = new TutorialFlag { key = key }; flags.Add(flag); }
      flag.intValue = value;
    }

    public void Normalize()
    {
      if (completedIds == null) completedIds = new List<string>();
      if (skippedIds == null) skippedIds = new List<string>();
      if (flags == null) flags = new List<TutorialFlag>();
      if (activeId == null) activeId = string.Empty;
      if (activeStepIndex < 0) activeStepIndex = 0;
    }

    TutorialFlag FindFlag(string key)
    {
      if (flags == null || string.IsNullOrEmpty(key)) return null;
      for (int i = 0; i < flags.Count; i++)
      {
        TutorialFlag flag = flags[i];
        if (flag != null && flag.key == key) return flag;
      }
      return null;
    }

    static bool Contains(List<string> list, string id)
    {
      if (list == null || string.IsNullOrEmpty(id)) return false;
      for (int i = 0; i < list.Count; i++) if (list[i] == id) return true;
      return false;
    }

    static void Remove(List<string> list, string id)
    {
      if (list == null || string.IsNullOrEmpty(id)) return;
      for (int i = list.Count - 1; i >= 0; i--) if (list[i] == id) list.RemoveAt(i);
    }
  }
}
