using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Showcase.Shared
{
    /// <summary>
    /// Minimal runtime uGUI builder: a screen overlay canvas, text blocks, and a bottom row of buttons.
    /// </summary>
    public class Hud
    {
        public static readonly Color ButtonColor = new Color(0.18f, 0.2f, 0.24f, 0.92f);
        public static readonly Color ButtonActiveColor = new Color(0.1f, 0.55f, 0.75f, 0.95f);
        public static readonly Color ErrorColor = new Color(1f, 0.35f, 0.3f);

        public RectTransform Root { get; private set; }
        public RectTransform ButtonRow { get; private set; }

        private Font font;

        public static Hud Create(string name)
        {
            var hud = new Hud();
            hud.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            hud.Root = canvasGo.GetComponent<RectTransform>();

            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var row = new GameObject("ButtonRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            hud.ButtonRow = row.GetComponent<RectTransform>();
            hud.ButtonRow.SetParent(hud.Root, false);
            hud.ButtonRow.anchorMin = new Vector2(0, 0);
            hud.ButtonRow.anchorMax = new Vector2(1, 0);
            hud.ButtonRow.pivot = new Vector2(0.5f, 0);
            hud.ButtonRow.anchoredPosition = new Vector2(0, 24);
            hud.ButtonRow.sizeDelta = new Vector2(-48, 64);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 12;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            return hud;
        }

        /// <summary>Text block anchored to a screen corner. anchor is (0,1) for top-left, (1,1) for top-right, etc.</summary>
        public Text AddText(string name, Vector2 anchor, Vector2 offset, Vector2 size, int fontSize, Color color, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(Root, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;

            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            go.GetComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            return text;
        }

        public Button AddButton(string label, float width, Action onClick)
        {
            var go = new GameObject("Button " + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.GetComponent<RectTransform>().SetParent(ButtonRow, false);
            go.GetComponent<LayoutElement>().preferredWidth = width;
            go.GetComponent<Image>().color = ButtonColor;
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(() => onClick());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.SetParent(go.transform, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = Vector2.zero;
            var text = textGo.GetComponent<Text>();
            text.font = font;
            text.fontSize = 24;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.text = label;
            text.raycastTarget = false;
            return button;
        }

        public static void SetLabel(Button button, string label)
        {
            button.GetComponentInChildren<Text>().text = label;
        }

        public static void SetActive(Button button, bool active)
        {
            button.GetComponent<Image>().color = active ? ButtonActiveColor : ButtonColor;
        }
    }
}
