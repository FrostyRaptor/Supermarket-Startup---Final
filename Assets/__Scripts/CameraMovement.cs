using UnityEngine;
using UnityEngine.InputSystem;

namespace Supermarket
{
  public class CameraMovement : MonoBehaviour
  {
    [Header("Inscribed")]
    public float moveSpeed = 15f;
    public float movementSmoothing = 10f;

    [Header("Bounds")]
    public bool clampToPlot = true;
    public Vector2 minXZ = new Vector2(-8f, -8f);
    public Vector2 maxXZ = new Vector2(8f, 8f);

    [Header("Zoom")]
    public float zoomSpeed = 0.02f;
    public float minZoom = 4f;
    public float maxZoom = 20f;
    public float zoomSmoothing = 10f;
    public bool zoomEnabled = true;

    [Header("Activity Signals")]
    public float meaningfulMoveDistance = 1.5f;
    public float meaningfulZoomDelta = 1f;

    public event System.Action MovedMeaningfully;
    public event System.Action ZoomedMeaningfully;

    public bool HasMovedMeaningfully { get; private set; }
    public bool HasZoomedMeaningfully { get; private set; }

    InputAction _moveAction;
    Camera _camera;
    float _movedDistance;
    float _zoomDelta;

    Vector3 targetPosition;
    float targetZoom;

    void Awake()
    {
      _camera = GetComponent<Camera>();

      // Replaces the legacy Horizontal/Vertical axes with an Input System action:
      // WASD, arrow keys, and the left gamepad stick all drive the same 2D value.
      _moveAction = new InputAction("CameraMove", InputActionType.Value);
      _moveAction.AddCompositeBinding("2DVector")
        .With("Up", "<Keyboard>/w")
        .With("Up", "<Keyboard>/upArrow")
        .With("Down", "<Keyboard>/s")
        .With("Down", "<Keyboard>/downArrow")
        .With("Left", "<Keyboard>/a")
        .With("Left", "<Keyboard>/leftArrow")
        .With("Right", "<Keyboard>/d")
        .With("Right", "<Keyboard>/rightArrow");
      _moveAction.AddBinding("<Gamepad>/leftStick");
    }

    void OnEnable()
    {
      if (_moveAction != null) _moveAction.Enable();
    }

    void OnDisable()
    {
      if (_moveAction != null) _moveAction.Disable();
    }

    void OnDestroy()
    {
      if (_moveAction != null)
      {
        _moveAction.Dispose();
        _moveAction = null;
      }
    }

    void Start()
    {
      targetPosition = transform.position;

      if (_camera == null) _camera = GetComponent<Camera>();
      if (_camera != null)
      {
        if (_camera.orthographic)
        {
          targetZoom = _camera.orthographicSize;
        }
        else
        {
          targetZoom = _camera.fieldOfView;
        }

        // Ensure configured limits are sane even if edited oddly in the Inspector.
        if (minZoom > maxZoom)
        {
          float tmp = minZoom;
          minZoom = maxZoom;
          maxZoom = tmp;
        }

        targetZoom = Mathf.Clamp(targetZoom, minZoom, maxZoom);
        ApplyZoom(targetZoom);
      }
    }

    void Update()
    {
      Vector2 move = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
      float horizontal = move.x;
      float vertical = move.y;

      Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
      Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
      Vector3 direction = (forward * vertical + right * horizontal).normalized;

      Vector3 moveDelta = direction * moveSpeed * Time.deltaTime;
      targetPosition += moveDelta;
      TrackMovement(moveDelta.magnitude);

      if (clampToPlot)
      {
        targetPosition.x = Mathf.Clamp(targetPosition.x, minXZ.x, maxXZ.x);
        targetPosition.z = Mathf.Clamp(targetPosition.z, minXZ.y, maxXZ.y);
      }

      float t = 1f - Mathf.Exp(-movementSmoothing * Time.deltaTime);
      transform.position = Vector3.Lerp(transform.position, targetPosition, t);

      HandleZoom();
    }

    void TrackMovement(float distance)
    {
      if (HasMovedMeaningfully || distance <= 0f) return;
      _movedDistance += distance;
      if (_movedDistance < meaningfulMoveDistance) return;
      HasMovedMeaningfully = true;
      if (MovedMeaningfully != null) MovedMeaningfully();
    }

    void TrackZoom(float delta)
    {
      if (HasZoomedMeaningfully || delta <= 0f) return;
      _zoomDelta += delta;
      if (_zoomDelta < meaningfulZoomDelta) return;
      HasZoomedMeaningfully = true;
      if (ZoomedMeaningfully != null) ZoomedMeaningfully();
    }

    void HandleZoom()
    {
      if (_camera == null || !zoomEnabled) return;

      Vector2 scroll = Mouse.current != null ? Mouse.current.scroll.ReadValue() : Vector2.zero;
      if (Mathf.Abs(scroll.y) > 0.01f)
      {
        // Positive scroll (wheel up) zooms in (smaller size/FOV), negative zooms out.
        targetZoom -= scroll.y * zoomSpeed;
        targetZoom = Mathf.Clamp(targetZoom, minZoom, maxZoom);
        TrackZoom(Mathf.Abs(scroll.y * zoomSpeed));
      }

      float currentZoom = _camera.orthographic ? _camera.orthographicSize : _camera.fieldOfView;
      float zoomT = 1f - Mathf.Exp(-zoomSmoothing * Time.deltaTime);
      float nextZoom = Mathf.Lerp(currentZoom, targetZoom, zoomT);

      // Snap when very close to avoid tiny float drift.
      if (Mathf.Abs(nextZoom - targetZoom) < 0.001f) nextZoom = targetZoom;
      ApplyZoom(nextZoom);
    }

    void ApplyZoom(float value)
    {
      if (_camera == null) return;

      if (_camera.orthographic)
      {
        _camera.orthographicSize = value;
      }
      else
      {
        _camera.fieldOfView = value;
      }
    }
  }
}
