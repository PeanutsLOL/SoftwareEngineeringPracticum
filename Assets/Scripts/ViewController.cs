using UnityEngine;

/// <summary>
/// Free tactical camera controller.
/// - WASD / arrow keys: move horizontally relative to the camera's yaw.
/// - Hold right mouse button and move the mouse: rotate the view (yaw / pitch).
/// - Mouse wheel: zoom in / out along the view direction.
/// - Space / Ctrl: rise / lower the camera.
/// - Hold Shift: faster movement, rotation and zoom.
/// The camera uses unscaled time so it can still move while the game is paused,
/// and is clamped to a configurable world-space box.
/// </summary>
public class ViewController : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("WASD / arrow key movement speed in world units per second.")]
    public float speed = 25f;

    [Tooltip("Degrees of rotation per screen pixel while holding right mouse button and moving the mouse.")]
    public float mouseLookSensitivity = 0.18f;

    [Tooltip("World units moved along the view direction per mouse-wheel step.")]
    public float zoomStep = 6f;

    [Tooltip("World units per second for Space (up) and Ctrl (down).")]
    public float verticalSpeed = 18f;

    [Tooltip("Speed multiplier while Shift is held.")]
    public float fastMultiplier = 2.2f;

    [Header("Movement range (world space)")]
    [Tooltip("Camera position is clamped inside min/max bounds after every move or zoom.")]
    public Vector3 minBounds = new Vector3(-28f, 10f, -48f);
    public Vector3 maxBounds = new Vector3(32f, 48f, 26f);

    [Header("Rotation limits")]
    [Tooltip("Maximum upward pitch in degrees (negative looks up, positive looks down).")]
    public float minPitch = -15f;
    [Tooltip("Maximum downward pitch in degrees.")]
    public float maxPitch = 85f;

    private float yaw;
    private float pitch;
    private bool hasAngles;
    private Vector2 lastMousePosition;
    private bool hasLastMousePosition;

    private void Awake()
    {
        SnapAnglesToTransform();
        ClampToBounds();
    }

    private void OnEnable()
    {
        if (!hasAngles)
            SnapAnglesToTransform();
    }

    private void OnValidate()
    {
        if (maxBounds.x < minBounds.x) maxBounds.x = minBounds.x;
        if (maxBounds.y < minBounds.y) maxBounds.y = minBounds.y;
        if (maxBounds.z < minBounds.z) maxBounds.z = minBounds.z;
        minPitch = Mathf.Clamp(minPitch, -89f, 89f);
        maxPitch = Mathf.Clamp(maxPitch, minPitch, 89f);
        mouseLookSensitivity = Mathf.Max(0f, mouseLookSensitivity);
        zoomStep = Mathf.Max(0f, zoomStep);
        verticalSpeed = Mathf.Max(0f, verticalSpeed);
        speed = Mathf.Max(0f, speed);
        fastMultiplier = Mathf.Max(1f, fastMultiplier);
    }

    private void Update()
    {
        // The win / lose screen is a final state; don't move the camera anymore.
        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying)
            return;

        // Legacy Input.GetAxis returns 0 while timeScale == 0, so read the keys directly
        // and use unscaledDeltaTime. This keeps camera movement working while paused.
        float h = ReadKeyAxis(KeyCode.A, KeyCode.D, KeyCode.LeftArrow, KeyCode.RightArrow);
        float v = ReadKeyAxis(KeyCode.S, KeyCode.W, KeyCode.DownArrow, KeyCode.UpArrow);
        if (Mathf.Abs(h) < 0.01f && Mathf.Abs(v) < 0.01f)
        {
            h = Input.GetAxisRaw("Horizontal");
            v = Input.GetAxisRaw("Vertical");
        }

        float vertical = (Input.GetKey(KeyCode.Space) ? 1f : 0f)
                         - ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) ? 1f : 0f);
        float scroll = Input.mouseScrollDelta.y;
        bool lookMode = Input.GetMouseButton(1);
        bool fast = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        // Mouse-look uses the pointer delta in screen pixels. This keeps it frame-rate
        // independent and still works while the game is paused (Time.timeScale == 0).
        Vector2 lookDelta = Vector2.zero;
        Vector2 mousePosition = Input.mousePosition;
        if (lookMode)
        {
            if (hasLastMousePosition)
                lookDelta = mousePosition - lastMousePosition;
            lastMousePosition = mousePosition;
            hasLastMousePosition = true;
        }
        else
        {
            hasLastMousePosition = false;
        }

        if (hasAngles)
            ApplyInput(new Vector2(h, v), vertical, scroll, lookMode, lookDelta, fast, deltaTime);
    }

    private static float ReadKeyAxis(KeyCode negativeKey, KeyCode positiveKey,
        KeyCode altNegativeKey, KeyCode altPositiveKey)
    {
        float value = 0f;
        if (Input.GetKey(negativeKey) || Input.GetKey(altNegativeKey))
            value -= 1f;
        if (Input.GetKey(positiveKey) || Input.GetKey(altPositiveKey))
            value += 1f;
        return value;
    }

    /// <summary>
    /// Applies one frame of already-read input. Exposed so the control scheme can be
    /// verified in Play Mode without synthesizing OS keyboard or mouse events.
    /// - moveInput: x = A/D, y = S/W
    /// - verticalInput: -1..1 (Ctrl..Space)
    /// - scrollSteps: mouse wheel delta (positive = zoom in)
    /// - lookMode: right mouse held; mouseLookDelta (screen pixels) rotates the view.
    ///   WASD, Space/Ctrl and the mouse wheel keep working at the same time.
    /// - fast: Shift held
    /// </summary>
    public void ApplyInput(Vector2 moveInput, float verticalInput, float scrollSteps,
        bool lookMode, Vector2 mouseLookDelta, bool fast, float deltaTime)
    {
        if (!hasAngles)
            SnapAnglesToTransform();

        float multiplier = fast ? Mathf.Max(1f, fastMultiplier) : 1f;

        if (deltaTime > 0f)
        {
            // Looking around with the right mouse button does not lock out movement:
            // WASD, Space/Ctrl and Shift remain usable while the view is being rotated.
            ApplyTranslation(moveInput, verticalInput, multiplier, deltaTime);
            if (lookMode)
                ApplyRotation(mouseLookDelta, multiplier);
        }

        if (Mathf.Abs(scrollSteps) > 0.0001f)
            ApplyZoom(scrollSteps, multiplier);
    }

    private void ApplyTranslation(Vector2 moveInput, float verticalInput, float multiplier, float deltaTime)
    {
        if (moveInput.sqrMagnitude > 1f)
            moveInput.Normalize();

        float yawRadians = yaw * Mathf.Deg2Rad;
        Vector3 forward = new Vector3(Mathf.Sin(yawRadians), 0f, Mathf.Cos(yawRadians));
        Vector3 right = new Vector3(Mathf.Cos(yawRadians), 0f, -Mathf.Sin(yawRadians));

        Vector3 delta = (forward * moveInput.y + right * moveInput.x) * (speed * multiplier);
        delta += Vector3.up * (verticalInput * verticalSpeed * multiplier);
        transform.position = ClampPosition(transform.position + delta * deltaTime);
    }

    private void ApplyRotation(Vector2 mouseDelta, float multiplier)
    {
        float sensitivity = mouseLookSensitivity * multiplier * GameSettings.CameraSensitivity;
        yaw = Mathf.Repeat(yaw + mouseDelta.x * sensitivity, 360f);
        // Moving the mouse up pitches the view upward, which means subtracting from
        // Unity's X euler angle (positive X in Unity looks down).
        pitch = Mathf.Clamp(pitch - mouseDelta.y * sensitivity, minPitch, maxPitch);
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    private void ApplyZoom(float scrollSteps, float multiplier)
    {
        Vector3 delta = transform.forward * (scrollSteps * zoomStep * multiplier);
        transform.position = ClampPosition(transform.position + delta);
    }

    /// <summary>Clamps the current camera position into the configured movement range.</summary>
    public void ClampToBounds()
    {
        transform.position = ClampPosition(transform.position);
    }

    public Vector3 ClampPosition(Vector3 position)
    {
        float minX = Mathf.Min(minBounds.x, maxBounds.x);
        float maxX = Mathf.Max(minBounds.x, maxBounds.x);
        float minY = Mathf.Min(minBounds.y, maxBounds.y);
        float maxY = Mathf.Max(minBounds.y, maxBounds.y);
        float minZ = Mathf.Min(minBounds.z, maxBounds.z);
        float maxZ = Mathf.Max(minBounds.z, maxBounds.z);
        return new Vector3(
            Mathf.Clamp(position.x, minX, maxX),
            Mathf.Clamp(position.y, minY, maxY),
            Mathf.Clamp(position.z, minZ, maxZ));
    }

    /// <summary>Reads the current transform rotation into the internal yaw/pitch state.</summary>
    public void SnapAnglesToTransform()
    {
        yaw = Mathf.Repeat(transform.eulerAngles.y, 360f);
        pitch = NormalizePitch(transform.eulerAngles.x);
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        hasAngles = true;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    private static float NormalizePitch(float x)
    {
        x = Mathf.Repeat(x, 360f);
        if (x > 180f)
            x -= 360f;
        return x;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 min = Vector3.Min(minBounds, maxBounds);
        Vector3 max = Vector3.Max(minBounds, maxBounds);
        Gizmos.color = new Color(1f, 0.78f, 0.28f, 0.8f);
        Gizmos.DrawWireCube((min + max) * 0.5f, max - min);
    }
}
