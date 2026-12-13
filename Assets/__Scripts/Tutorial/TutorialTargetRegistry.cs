using System.Collections.Generic;
using UnityEngine;

namespace Supermarket.Tutorial
{
  public class TutorialTargetRegistry : MonoBehaviour
  {
    readonly Dictionary<string, RectTransform> _uiTargets = new Dictionary<string, RectTransform>();
    readonly Dictionary<string, Transform> _worldTargets = new Dictionary<string, Transform>();

    public void RegisterUI(string key, RectTransform target)
    {
      if (string.IsNullOrEmpty(key) || target == null) return;
      _uiTargets[key] = target;
    }

    public void RegisterWorld(string key, Transform target)
    {
      if (string.IsNullOrEmpty(key) || target == null) return;
      _worldTargets[key] = target;
    }

    public RectTransform ResolveUI(string key)
    {
      if (string.IsNullOrEmpty(key)) return null;
      RectTransform target;
      _uiTargets.TryGetValue(key, out target);
      return target;
    }

    public Transform ResolveWorld(string key)
    {
      if (string.IsNullOrEmpty(key)) return null;
      Transform target;
      _worldTargets.TryGetValue(key, out target);
      return target;
    }
  }
}
