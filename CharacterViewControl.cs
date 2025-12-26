using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using System;

namespace RievelGame
{
    public class CharacterViewControl : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private const float ROTATION_SPEED = 0.2f;
        private const float MOVE_SPEED = 0.01f;
        private const float ZOOM_LERP_SPEED = 8f;

        private const float MIN_ORTHO = 0.5f;  
        private const float MAX_ORTHO = 1.2f;  
        private const float ZOOM_STEP_SIZE = 0.02f;
        private const float ZOOM_SPEED_ORTHO = 0.001f;
        private const float CAMERA_MAX_POINT = 0.7f;
        private const float DEFAULT_ORTHO = 1.2f;

        private const float RESET_CAMERA_Y = 0.81f;
        private const float RESET_ORTHO = 1.2f;
        private const float RESET_CHAR_Y = -0.18f;

        private const bool USE_LOCAL_Y = true;

        private const float DRAG_Y_SPEED = 0.003f;
        private const float MIN_Y_POS = -0.7f;
        private const float MAX_Y_POS = 0.4f;

        private const float AXIS_LOCK_DEADZONE = 6f;
        private const bool LOCK_CAMERA_Y_ON_ZOOM = true;

        [Header("References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Transform characterTransform;
        [SerializeField] private RectTransform controlArea;
        [SerializeField] private Transform verticalTarget;

        private bool isCostumeMode;

        private bool isDragging;
        private float initialOrthoSize;
        private float targetOrthoSize;
        private float initialDistance;
        private bool isTouching;

        private float cameraStartPoint = 0.7f;
        private float fixedCameraY;

        private enum DragMode { None, Horizontal, Vertical }
        private DragMode dragMode = DragMode.None;
        private Vector2 dragAccum;
        private float startYForVertical;

        private Action<Vector2> _moveHandler;
        private Action<float> _zoomHandler;

        public void SetCostumeMode(bool enable) => isCostumeMode = enable;
        public void EnableCostumeMode() { isCostumeMode = true; Debug.Log("Enable Costume Mode"); }
        public void DisableCostumeMode() { isCostumeMode = false; Debug.Log("Disable Costume Mode"); }

        private void OnEnable()
        {
            if (TouchInput.Instance != null)
            {
                _moveHandler = OnPanDelta;
                _zoomHandler = (delta) => ZoomCharacter(delta * ZOOM_SPEED_ORTHO);

                TouchInput.Instance.MoveAction += _moveHandler;
                TouchInput.Instance.ZoomAction += _zoomHandler;
            }
        }

        private void OnDisable()
        {
            if (TouchInput.Instance != null)
            {
                if (_moveHandler != null) TouchInput.Instance.MoveAction -= _moveHandler;
                if (_zoomHandler != null) TouchInput.Instance.ZoomAction -= _zoomHandler;
            }
            _moveHandler = null;
            _zoomHandler = null;
        }

        private void Start()
        {
            if (verticalTarget == null) verticalTarget = characterTransform;
            if (targetCamera == null) return;

            cameraStartPoint = targetCamera.transform.position.y;
            fixedCameraY = cameraStartPoint;

            if (targetCamera.orthographic)
            {
                float init = targetCamera.orthographicSize <= 0f ? DEFAULT_ORTHO : targetCamera.orthographicSize;
                initialOrthoSize = Mathf.Clamp(init, MIN_ORTHO, MAX_ORTHO);
                targetOrthoSize = initialOrthoSize;
                targetCamera.orthographicSize = initialOrthoSize;
            }

            if (LOCK_CAMERA_Y_ON_ZOOM)
            {
                var p = targetCamera.transform.position;
                p.y = fixedCameraY;
                targetCamera.transform.position = p;
            }
            else
            {
                float percentage = 1 - (targetOrthoSize - MIN_ORTHO) / (MAX_ORTHO - MIN_ORTHO);
                targetCamera.transform.position = new Vector3(
                    targetCamera.transform.position.x,
                    cameraStartPoint + CAMERA_MAX_POINT * percentage,
                    targetCamera.transform.position.z
                );
            }

            ResetCamera();
        }

        void Update()
        {
            if (OpenMenu.Instance != null)
            {
                if (isCostumeMode && !OpenMenu.Instance.IsCostumeOpen())
                    return;
            }

            if (targetCamera != null && targetCamera.orthographic)
            {
                targetCamera.orthographicSize = Mathf.Lerp(
                    targetCamera.orthographicSize,
                    targetOrthoSize,
                    Time.deltaTime * ZOOM_LERP_SPEED
                );
            }

            if (isCostumeMode && !LOCK_CAMERA_Y_ON_ZOOM)
            {
                MoveCharacterYWithZoom();
            }

#if UNITY_EDITOR || UNITY_STANDALONE
            HandleMouseAxisLock();
#endif
        }

        private void OnPanDelta(Vector2 delta)
        {
            if (!isTouching) return;

            if (!isCostumeMode)
            {
                RotateCharacter(delta.x);
                return;
            }

            if (dragMode == DragMode.None)
            {
                dragAccum += delta;
                if (dragAccum.magnitude < AXIS_LOCK_DEADZONE) return;

                dragMode = Mathf.Abs(dragAccum.x) > Mathf.Abs(dragAccum.y) ? DragMode.Horizontal : DragMode.Vertical;
                if (dragMode == DragMode.Vertical) startYForVertical = GetCurrentY();
            }

            if (dragMode == DragMode.Horizontal) RotateCharacter(delta.x);
            else if (dragMode == DragMode.Vertical) ApplyVerticalDrag(delta.y);
        }

        private float GetCurrentY()
        {
            if (verticalTarget == null) return 0f;
            return USE_LOCAL_Y ? verticalTarget.localPosition.y : verticalTarget.position.y;
        }

        private void SetCurrentY(float y)
        {
            if (verticalTarget == null) return;
            y = Mathf.Clamp(y, MIN_Y_POS, MAX_Y_POS);

            if (USE_LOCAL_Y)
            {
                var p = verticalTarget.localPosition; p.y = y; verticalTarget.localPosition = p;
            }
            else
            {
                var p = verticalTarget.position; p.y = y; verticalTarget.position = p;
            }
        }

        private void ApplyVerticalDrag(float dyPixels)
        {
            if (!isCostumeMode) return;
            float cur = GetCurrentY();
            float next = cur + dyPixels * DRAG_Y_SPEED;
            SetCurrentY(next);
        }

        private void HandleMouseAxisLock()
        {
            if (Mouse.current == null || targetCamera == null || !targetCamera.orthographic) return;

            bool mouseHeld = Mouse.current.leftButton.isPressed;

            if (mouseHeld && controlArea != null)
            {
                Vector2 mousePos = Mouse.current.position.ReadValue();
                if (!IsPointerOverControlArea(mousePos)) mouseHeld = false;
            }

            if (mouseHeld)
            {
                Vector2 mouseDelta = Mouse.current.delta.ReadValue();
                if (mouseDelta != Vector2.zero)
                {
                    if (!isCostumeMode) RotateCharacter(mouseDelta.x);
                    else OnPanDelta(mouseDelta);
                }

                if (isCostumeMode)
                {
                    float scroll = Mouse.current.scroll.ReadValue().y;
                    if (scroll != 0)
                    {
                        float scrollSteps = scroll / 120f;
                        ZoomCharacter(scrollSteps * ZOOM_STEP_SIZE);
                    }
                }
            }
        }

        void RotateCharacter(float deltaX)
        {
            if (!isTouching) return;
            float rotationY = -deltaX * ROTATION_SPEED;
            characterTransform.Rotate(0f, rotationY, 0f, Space.World);
        }

        void MoveCharacterYWithZoom()
        {
            if (!isCostumeMode) return;

            float percentage = 1 - (targetOrthoSize - MIN_ORTHO) / (MAX_ORTHO - MIN_ORTHO);
            targetCamera.transform.position = new Vector3(
                targetCamera.transform.position.x,
                Mathf.Lerp(targetCamera.transform.position.y,
                           cameraStartPoint + CAMERA_MAX_POINT * percentage,
                           Time.deltaTime * ZOOM_LERP_SPEED),
                targetCamera.transform.position.z
            );
        }

        void ZoomCharacter(float delta)
        {
            if (!isCostumeMode) return;

            float before = targetOrthoSize;
            targetOrthoSize = Mathf.Clamp(targetOrthoSize - delta, MIN_ORTHO, MAX_ORTHO);

            if (Mathf.Approximately(targetOrthoSize, MIN_ORTHO) && targetOrthoSize != before)
                Debug.Log("Reached min zoom (0.5)");
            else if (Mathf.Approximately(targetOrthoSize, MAX_ORTHO) && targetOrthoSize != before)
                Debug.Log("Reached max zoom (1.3)");

            if (LOCK_CAMERA_Y_ON_ZOOM && targetCamera != null)
            {
                var p = targetCamera.transform.position;
                p.y = fixedCameraY;
                targetCamera.transform.position = p;
            }
        }

        private bool IsPointerOverControlArea(Vector2 screenPosition)
        {
            if (controlArea == null) return true;
            return RectTransformUtility.RectangleContainsScreenPoint(controlArea, screenPosition, null);
        }

        public void ResetRotation()
        {
            Vector3 euler = characterTransform.eulerAngles;
            euler.y = 180f;
            characterTransform.eulerAngles = euler;
        }

        public void ResetZoom()
        {
            if (targetCamera != null && targetCamera.orthographic)
            {
                targetOrthoSize = Mathf.Clamp(RESET_ORTHO, MIN_ORTHO, MAX_ORTHO);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (controlArea != null && !IsPointerOverControlArea(eventData.position)) return;

            isTouching = true;
            dragMode = DragMode.None;
            dragAccum = Vector2.zero;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            isTouching = false;
            dragMode = DragMode.None;
            dragAccum = Vector2.zero;
        }

        public void ResetAllPosition()
        {
            ResetRotation();

            if (targetCamera != null && targetCamera.orthographic)
            {
                targetOrthoSize = Mathf.Clamp(RESET_ORTHO, MIN_ORTHO, MAX_ORTHO);
                targetCamera.orthographicSize = targetOrthoSize;
            }

            if (targetCamera != null)
            {
                var p = targetCamera.transform.position;
                p.y = RESET_CAMERA_Y;
                targetCamera.transform.position = p;
            }

            if (verticalTarget != null)
            {
                SetCurrentY(Mathf.Clamp(RESET_CHAR_Y, MIN_Y_POS, MAX_Y_POS));
            }
        }

        public void ResetViewImmediate(float ortho = -1f)
        {
            if (targetCamera == null || !targetCamera.orthographic) return;

            isTouching = false;
            isDragging = false;
            initialDistance = 0f;

            dragMode = DragMode.None;
            dragAccum = Vector2.zero;

            float o = (ortho < 0f) ? RESET_ORTHO : ortho;
            targetOrthoSize = Mathf.Clamp(o, MIN_ORTHO, MAX_ORTHO);
            targetCamera.orthographicSize = targetOrthoSize;

            var pos = targetCamera.transform.position;
            pos.y = RESET_CAMERA_Y;
            targetCamera.transform.position = pos;
        }

        public void ResetVerticalPosition(float y)
        {
            if (verticalTarget == null) return;

            y = Mathf.Clamp(y, MIN_Y_POS, MAX_Y_POS);

            if (USE_LOCAL_Y)
            {
                var p = verticalTarget.localPosition; p.y = y; verticalTarget.localPosition = p;
            }
            else
            {
                var p = verticalTarget.position; p.y = y; verticalTarget.position = p;
            }
        }
        public void ResetProjectionSize()
        {
            if (targetCamera != null && targetCamera.orthographic)
            {
                targetOrthoSize = RESET_ORTHO;              
                targetCamera.orthographicSize = RESET_ORTHO;
                Debug.Log($"Camera projection size reset to {RESET_ORTHO}");
            }
        }
        public void ResetCamera()
        {
            ResetRotation();
            ResetViewImmediate(RESET_ORTHO);
            ResetVerticalPosition(RESET_CHAR_Y);
            ResetProjectionSize();

            if (targetCamera != null)
            {
                var pos = targetCamera.transform.position;
                pos.y = RESET_CAMERA_Y;
                targetCamera.transform.position = pos;
            }
        }
    }
}
