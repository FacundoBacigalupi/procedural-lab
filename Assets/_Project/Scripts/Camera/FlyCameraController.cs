using UnityEngine;
using UnityEngine.InputSystem;

namespace ProceduralLab.Camera
{
    // First-person fly camera for navigating 3D procedural scenes.
    //
    // Controls:
    //   Mouse               — look around (cursor locked and hidden)
    //   Escape              — unlock cursor (click game view to re-lock)
    //   WASD / Arrows       — move on the horizontal XZ plane (ignores camera tilt)
    //   Space               — move UP   (world Y)
    //   Ctrl                — move DOWN (world Y)
    //   Shift               — fast mode (4x speed)
    //   Scroll wheel        — adjust base movement speed
    public class FlyCameraController : MonoBehaviour
    {
        [Header("Movement")]
        [Range(0.5f, 100f)]
        [SerializeField] private float moveSpeed           = 10f;
        [Range(1f, 10f)]
        [SerializeField] private float fastSpeedMultiplier = 4f;

        [Header("Look")]
        [Range(0.01f, 0.5f)]
        [SerializeField] private float lookSensitivity = 0.05f;

        private float _yaw;
        private float _pitch;
        private bool  _cursorLocked;

        private void Start()
        {
            Vector3 angles = transform.eulerAngles;
            _yaw   = angles.y;
            _pitch = angles.x;
            LockCursor();
        }

        private void Update()
        {
            HandleCursorToggle();
            if (_cursorLocked)
            {
                HandleMouseLook();
                HandleMovement();
                HandleSpeedScroll();
            }
        }

        // Escape unlocks the cursor so the Inspector can be used.
        // Clicking anywhere in the Game view re-locks it.
        private void HandleCursorToggle()
        {
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
                UnlockCursor();
            else if (Mouse.current.leftButton.wasPressedThisFrame && !_cursorLocked)
                LockCursor();
        }

        private void HandleMouseLook()
        {
            Vector2 delta = Mouse.current.delta.ReadValue();
            _yaw   += delta.x * lookSensitivity;
            _pitch -= delta.y * lookSensitivity;
            _pitch  = Mathf.Clamp(_pitch, -89f, 89f);
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        private void HandleMovement()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            bool  fast  = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            float speed = fast ? moveSpeed * fastSpeedMultiplier : moveSpeed;

            float h = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f)
                    - (kb.aKey.isPressed || kb.leftArrowKey.isPressed  ? 1f : 0f);
            float v = (kb.wKey.isPressed || kb.upArrowKey.isPressed    ? 1f : 0f)
                    - (kb.sKey.isPressed || kb.downArrowKey.isPressed  ? 1f : 0f);
            float u = (kb.spaceKey.isPressed ? 1f : 0f)
                    - (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed ? 1f : 0f);

            // WASD uses only the horizontal component of the camera's axes so the camera
            // glides flat over the terrain even when looking up or down.
            Vector3 flatForward = Vector3.Scale(transform.forward, new Vector3(1, 0, 1)).normalized;
            Vector3 flatRight   = Vector3.Scale(transform.right,   new Vector3(1, 0, 1)).normalized;

            Vector3 move = flatRight   * h
                         + flatForward * v
                         + Vector3.up  * u;

            transform.position += move * speed * Time.deltaTime;
        }

        // Scroll wheel changes base speed for comfortable navigation at any terrain scale.
        // New Input System returns ~120 per notch on Windows, so we scale down.
        private void HandleSpeedScroll()
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.1f)
                moveSpeed = Mathf.Clamp(moveSpeed + scroll * 0.05f, 0.5f, 500f);
        }

        private void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible   = false;
            _cursorLocked    = true;
        }

        private void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible   = true;
            _cursorLocked    = false;
        }
    }
}
