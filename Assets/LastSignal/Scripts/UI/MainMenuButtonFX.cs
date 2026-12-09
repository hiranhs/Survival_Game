using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastSignal.UI
{
    [RequireComponent(typeof(Button))]
    public class MainMenuButtonFX : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        [Header("Target References")]
        public Text labelText;
        public Image accentBar;
        public MainMenuController menuController;

        [Header("Color Styling")]
        public Color normalColor = Color.white;
        public Color hoverColor = new Color(0.88f, 0.14f, 0.14f, 1f);
        public Color pressedColor = new Color(0.68f, 0.08f, 0.08f, 1f);

        [Header("Zoom & Motion")]
        public float hoverScale = 1.12f;
        public float hoverSlidePixels = 10f;
        public float transitionSpeed = 12f;

        private RectTransform _rect;
        private Button _button;
        private Vector2 _baseAnchoredPos;
        private bool _capturedBasePos;
        private bool _isHovered;
        private bool _isPressed;
        private float _hoverLerp;

        private void Awake()
        {
            _rect = GetComponent<RectTransform>();
            _button = GetComponent<Button>();
            if (labelText == null) labelText = GetComponentInChildren<Text>(true);
            if (menuController == null) menuController = FindFirstObjectByType<MainMenuController>();

            CaptureBasePosition();
            ApplyVisualsImmediate(0f);
        }

        private void OnEnable()
        {
            _isHovered = false;
            _isPressed = false;
            _hoverLerp = 0f;
            CaptureBasePosition();
            ApplyVisualsImmediate(0f);
        }

        private void CaptureBasePosition()
        {
            if (!_capturedBasePos && _rect != null)
            {
                _baseAnchoredPos = _rect.anchoredPosition;
                _capturedBasePos = true;
            }
        }

        private void Update()
        {
            float target = (_isHovered && (_button == null || _button.interactable)) ? 1f : 0f;
            _hoverLerp = Mathf.MoveTowards(_hoverLerp, target, Time.unscaledDeltaTime * transitionSpeed);
            float eased = SmoothOutCubic(_hoverLerp);
            ApplyVisualsImmediate(eased);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            if (!_isHovered)
            {
                _isHovered = true;
                if (menuController != null)
                {
                    menuController.PlayHoverSound();
                }
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            _isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_button != null && !_button.interactable) return;
            _isPressed = true;
            if (menuController != null)
            {
                menuController.PlayClickSound();
            }
        }

        private void ApplyVisualsImmediate(float t)
        {
            if (_rect != null)
            {
                float s = Mathf.Lerp(1f, hoverScale, t);
                _rect.localScale = new Vector3(s, s, 1f);

                if (_capturedBasePos)
                {
                    _rect.anchoredPosition = _baseAnchoredPos + new Vector2(hoverSlidePixels * t, 0f);
                }
            }

            if (labelText != null)
            {
                Color targetCol = _isPressed ? pressedColor : Color.Lerp(normalColor, hoverColor, t);
                labelText.color = targetCol;
            }

            if (accentBar != null)
            {
                Color barCol = hoverColor;
                barCol.a = t * 0.92f;
                accentBar.color = barCol;
                accentBar.rectTransform.localScale = new Vector3(Mathf.Max(0.001f, t), 1f, 1f);
            }
        }

        private static float SmoothOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            float inv = 1f - x;
            return 1f - inv * inv * inv;
        }
    }
}

