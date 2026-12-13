using System.Collections.Generic;
using Supermarket.Building;
using UnityEngine;

namespace Supermarket.Customers
{
  /// <summary>
  /// Cosmetic-only customer mover. Follows grid-planned waypoints, pauses to
  /// "browse", then continues to the next stop. It never touches sales, economy,
  /// inventory, or save data.
  /// </summary>
  public class CustomerWalker : MonoBehaviour
  {
    public enum WalkerState
    {
      Idle,
      Moving,
      Browsing,
      Leaving,
      Done
    }

    readonly List<Vector3> _waypoints = new List<Vector3>();

    CosmeticCustomerSpawner _owner;
    float _speed = 2.5f;
    float _turnSpeed = 540f;
    float _browseSecondsRemaining;
    int _waypointIndex;
    float _stuckSeconds;
    Vector3 _lastPosition;

    public WalkerState State { get; private set; }
    public bool IsDone { get { return State == WalkerState.Done; } }

    public void Initialize(CosmeticCustomerSpawner owner, float speed)
    {
      _owner = owner;
      _speed = Mathf.Max(0.1f, speed);
      _stuckSeconds = 0f;
      _lastPosition = transform.position;
    }

    public void SetRoute(List<Vector3> worldPoints, bool leaving)
    {
      _waypoints.Clear();
      if (worldPoints != null)
      {
        for (int i = 0; i < worldPoints.Count; i++) _waypoints.Add(worldPoints[i]);
      }

      _waypointIndex = 0;
      _browseSecondsRemaining = 0f;
      _stuckSeconds = 0f;
      _lastPosition = transform.position;
      State = _waypoints.Count > 0 ? (leaving ? WalkerState.Leaving : WalkerState.Moving) : WalkerState.Idle;
    }

    public void Tick(float deltaTime)
    {
      if (IsDone) return;
      if (deltaTime <= 0f) return;

      if (State == WalkerState.Browsing)
      {
        _browseSecondsRemaining -= deltaTime;
        if (_browseSecondsRemaining <= 0f)
        {
          if (_owner != null) _owner.OnWalkerFinishedBrowse(this);
          else Finish();
        }
        return;
      }

      if (State != WalkerState.Moving && State != WalkerState.Leaving) return;
      if (_waypointIndex >= _waypoints.Count)
      {
        ReachDestination();
        return;
      }

      Vector3 target = _waypoints[_waypointIndex];
      Vector3 current = transform.position;
      Vector3 toTarget = target - current;
      toTarget.y = 0f;

      float step = _speed * deltaTime;
      float dist = toTarget.magnitude;
      if (dist <= 0.05f || dist <= step)
      {
        transform.position = target;
        _waypointIndex++;
        _stuckSeconds = 0f;
        if (_waypointIndex >= _waypoints.Count) ReachDestination();
        return;
      }

      Vector3 move = toTarget / dist * step;
      transform.position = current + move;

      Vector3 dir = toTarget.normalized;
      if (dir.sqrMagnitude > 0.0001f)
      {
        Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, _turnSpeed * deltaTime);
      }

      // Stuck detection: if we barely moved, ask owner to repath/retire.
      float moved = (transform.position - _lastPosition).sqrMagnitude;
      if (moved < 0.000001f) _stuckSeconds += deltaTime;
      else _stuckSeconds = 0f;
      _lastPosition = transform.position;

      if (_stuckSeconds > 1.5f && _owner != null)
      {
        _stuckSeconds = 0f;
        _owner.OnWalkerStuck(this);
      }
    }

    public void BeginBrowse(float seconds)
    {
      _browseSecondsRemaining = Mathf.Max(0.1f, seconds);
      State = WalkerState.Browsing;
    }

    void ReachDestination()
    {
      if (_owner != null) _owner.OnWalkerReachedDestination(this);
      else Finish();
    }

    public void Finish()
    {
      State = WalkerState.Done;
    }

    public bool TryGetCurrentTarget(out Vector3 target)
    {
      if (_waypointIndex >= 0 && _waypointIndex < _waypoints.Count)
      {
        target = _waypoints[_waypointIndex];
        return true;
      }

      target = default;
      return false;
    }
  }
}
