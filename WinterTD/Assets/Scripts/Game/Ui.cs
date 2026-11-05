using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WinterTD.Game
{
    /// <summary>
    /// 코드로 uGUI 를 만드는 작은 도우미. 씬/프리팹 없이 빈 씬에서 바로 실행되도록.
    /// 나중에 디자이너가 프리팹 UI 로 바꿔도 GameHud 의 로직은 그대로 쓸 수 있다.
    /// </summary>
    public static class Ui
    {
        public static Font Font;

        public static Font DefaultFont()
        {
            if (Font != null) return Font;
            // Unity 2022.2+ : LegacyRuntime.ttf, 그 이전 : Arial.ttf
            try { Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (Font == null) try { Font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return Font;
        }

        public static Canvas CreateCanvas(string name)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            EnsureEventSystem();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            // 새 Input System 전용 프로젝트: 패키지의 모듈을 리플렉션으로 붙인다 (asmdef 의존성 없이)
            var t = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
            if (t != null) es.AddComponent(t);
            else Debug.LogWarning("Input System UI module not found");
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        /// <summary>노치/펀치홀 대응: 안전 영역에 맞춘 루트</summary>
        public static RectTransform SafeArea(Transform canvas)
        {
            var rt = Rect("SafeArea", canvas);
            var safe = Screen.safeArea;
            var size = new Vector2(Screen.width, Screen.height);
            if (size.x > 0 && size.y > 0)
            {
                rt.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
                rt.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
            }
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>앵커(0~1)와 픽셀 오프셋으로 배치</summary>
        public static RectTransform Place(this RectTransform rt, float minX, float minY, float maxX, float maxY, float pad = 0f)
        {
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
            return rt;
        }

        public static Image Panel(string name, Transform parent, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        public static Text Label(string name, Transform parent, string text, int size = 40, TextAnchor anchor = TextAnchor.MiddleCenter, Color? color = null)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = DefaultFont();
            t.text = text;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color ?? Palette.UiText;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static Button Button(string name, Transform parent, string text, Action onClick, Color? color = null, int fontSize = 40)
        {
            var img = Panel(name, parent, color ?? Palette.UiPanel);
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.highlightedColor = new Color(1.1f, 1.1f, 1.1f);
            cb.pressedColor = new Color(0.75f, 0.8f, 0.9f);
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            b.colors = cb;
            b.onClick.AddListener(() => { AudioDirector.Instance?.Play("sfx_ui_tap"); onClick?.Invoke(); });
            var label = Label("Label", img.transform, text, fontSize);
            label.rectTransform.offsetMin = new Vector2(8, 4);
            label.rectTransform.offsetMax = new Vector2(-8, -4);
            return b;
        }

        public static void SetText(this Button b, string text) => b.GetComponentInChildren<Text>().text = text;

        public static InputField Input(string name, Transform parent, string placeholder, int fontSize = 40)
        {
            var img = Panel(name, parent, new Color(1, 1, 1, 0.12f));
            var field = img.gameObject.AddComponent<InputField>();
            var text = Label("Text", img.transform, "", fontSize, TextAnchor.MiddleLeft);
            text.rectTransform.offsetMin = new Vector2(20, 0);
            text.supportRichText = false;
            var ph = Label("Placeholder", img.transform, placeholder, fontSize, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.4f));
            ph.rectTransform.offsetMin = new Vector2(20, 0);
            field.textComponent = text;
            field.placeholder = ph;
            return field;
        }

        /// <summary>가로 막대 (체력 등). 반환값의 fillAmount 대신 anchorMax.x 로 조절</summary>
        public static RectTransform Bar(string name, Transform parent, Color bg, Color fill)
        {
            var back = Panel(name, parent, bg);
            back.raycastTarget = false;
            var f = Panel("Fill", back.transform, fill);
            f.raycastTarget = false;
            return f.rectTransform;
        }

        public static void SetBar(RectTransform fill, float ratio)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        }
    }

    /// <summary>
    /// 화면 전체를 덮는 투명 터치 판. uGUI 이벤트로 받으므로 구/신 Input System 모두 동작.
    /// 탭 = 칸 선택, 좌우 스와이프 = 다른 플레이어 보드로 이동 (TFT 처럼).
    /// </summary>
    public sealed class BoardTouchSurface : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IEndDragHandler, IDragHandler
    {
        public Action<Vector2> OnTap;
        public Action<int> OnSwipe; // -1 왼쪽, +1 오른쪽
        private Vector2 _dragStart;
        private bool _dragging;

        public void OnPointerClick(PointerEventData e) { if (!_dragging) OnTap?.Invoke(e.position); }
        public void OnBeginDrag(PointerEventData e) { _dragging = true; _dragStart = e.position; }
        public void OnDrag(PointerEventData e) { }
        public void OnEndDrag(PointerEventData e)
        {
            _dragging = false;
            var d = e.position - _dragStart;
            if (Mathf.Abs(d.x) > Screen.width * 0.18f && Mathf.Abs(d.x) > Mathf.Abs(d.y) * 1.5f)
                OnSwipe?.Invoke(d.x < 0 ? 1 : -1);
        }
    }
}
