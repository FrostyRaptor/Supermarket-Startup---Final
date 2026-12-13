using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket.Building
{
  /// <summary>
  /// Marks a section's wall geometry as build-mode visual treatment. Wall
  /// renderers stay visible at all times: they use their authored materials
  /// during normal play and switch to a translucent material while build mode
  /// is active. Colliders are untouched, so physical walls stay physical.
  /// </summary>
  [DisallowMultipleComponent]
  public class BuildModeBarrier : MonoBehaviour
  {
    [Tooltip("Controller that owns build mode. Found automatically when left empty.")]
    public BuildController controller;

    [Tooltip("Material applied to wall renderers while build mode is active.")]
    public Material translucentMaterial;

    [Tooltip("Child names whose renderers are not section walls (for example, loading dock doors).")]
    public string[] excludedNamePrefixes = { "LoadingDockDoor" };

    Renderer[] _renderers = new Renderer[0];
    Material[][] _normalMaterials;
    ShadowCastingMode[] _normalShadowCasting;
    bool _subscribed;
    bool _cached;

    void Awake()
    {
      CacheParts();
    }

    void Start()
    {
      ResolveController();
      Apply();
    }

    void OnEnable()
    {
      if (!_cached) CacheParts();
      ResolveController();
      Apply();
    }

    void OnDisable()
    {
      Unsubscribe();
    }

    void OnDestroy()
    {
      Unsubscribe();
    }

    void CacheParts()
    {
      Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
      List<Renderer> walls = new List<Renderer>(allRenderers.Length);
      for (int i = 0; i < allRenderers.Length; i++)
      {
        if (allRenderers[i] != null && !IsExcluded(allRenderers[i])) walls.Add(allRenderers[i]);
      }

      _renderers = walls.ToArray();
      _normalMaterials = new Material[_renderers.Length][];
      _normalShadowCasting = new ShadowCastingMode[_renderers.Length];
      for (int i = 0; i < _renderers.Length; i++)
      {
        _normalMaterials[i] = _renderers[i].sharedMaterials;
        _normalShadowCasting[i] = _renderers[i].shadowCastingMode;
      }
      _cached = true;
    }

    bool IsExcluded(Renderer renderer)
    {
      if (excludedNamePrefixes == null || excludedNamePrefixes.Length == 0) return false;

      Transform current = renderer.transform;
      while (current != null && current != transform)
      {
        string name = current.gameObject.name;
        if (!string.IsNullOrEmpty(name))
        {
          for (int i = 0; i < excludedNamePrefixes.Length; i++)
          {
            if (!string.IsNullOrEmpty(excludedNamePrefixes[i]) &&
                name.StartsWith(excludedNamePrefixes[i], StringComparison.OrdinalIgnoreCase))
            {
              return true;
            }
          }
        }
        current = current.parent;
      }
      return false;
    }

    void ResolveController()
    {
      if (controller == null) controller = FindFirstObjectByType<BuildController>();
      if (_subscribed || controller == null) return;

      controller.StateChanged += Apply;
      _subscribed = true;
    }

    void Unsubscribe()
    {
      if (!_subscribed) return;
      if (controller != null) controller.StateChanged -= Apply;
      _subscribed = false;
    }

    public void Apply()
    {
      if (!_cached) CacheParts();

      bool translucent = controller != null && controller.IsInBuildMode &&
                         translucentMaterial != null;

      for (int i = 0; i < _renderers.Length; i++)
      {
        Renderer renderer = _renderers[i];
        if (renderer == null) continue;

        if (translucent)
        {
          Material[] slots = new Material[_normalMaterials[i].Length];
          for (int slot = 0; slot < slots.Length; slot++)
          {
            slots[slot] = translucentMaterial;
          }
          renderer.sharedMaterials = slots;
          renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        else
        {
          renderer.sharedMaterials = _normalMaterials[i];
          renderer.shadowCastingMode = _normalShadowCasting[i];
        }
      }
    }
  }
}
