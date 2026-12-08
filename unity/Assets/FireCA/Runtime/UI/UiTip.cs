using UnityEngine;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>
    /// The tooltip of a control (docs/decisions.md, decision D47). UI Toolkit shows no tooltip in a player, so the
    /// app draws its own: one card of text near the pointer, after the pointer rests on a control.
    /// </summary>
    public static class UiTip
    {
        public const string CardName = "tooltip";
        /// <summary>The time that the pointer rests on a control before the tooltip shows, ms.</summary>
        public const long DelayMs = 450;
        const float MaxWidth = 340f;

        static VisualElement _owner;
        static Label _card;
        static IVisualElementScheduledItem _pending;

        /// <summary>The text of the tooltip that is on show, or an empty text.</summary>
        public static string Shown { get; private set; } = "";

        /// <summary>Gives a control a tooltip. Returns the control.</summary>
        public static T Set<T>(T element, string text) where T : VisualElement
        {
            if (element == null || string.IsNullOrEmpty(text)) return element;
            // The tests and a later version of UI Toolkit read the text from the standard property.
            element.tooltip = text;
            element.RegisterCallback<PointerEnterEvent>(e =>
            {
                _pending?.Pause();
                _owner = element;
                Vector2 at = e.position;
                _pending = element.schedule.Execute(() => Show(element, at)).StartingIn(DelayMs);
            });
            element.RegisterCallback<PointerLeaveEvent>(e => Hide(element));
            element.RegisterCallback<PointerDownEvent>(e => Hide(element), TrickleDown.TrickleDown);
            element.RegisterCallback<DetachFromPanelEvent>(e => Hide(element));
            return element;
        }

        /// <summary>The text of the tooltip of a control, or null.</summary>
        public static string TextOf(VisualElement element) => element != null ? element.tooltip : null;

        static Label Card(VisualElement root)
        {
            Label card = root.Q<Label>(CardName);
            if (card != null) return card;
            card = UiStyle.Text_("", "fc-card", "fc-tip");
            card.name = CardName;
            card.pickingMode = PickingMode.Ignore;
            card.style.position = Position.Absolute;
            card.style.maxWidth = MaxWidth;
            card.style.whiteSpace = WhiteSpace.Normal;
            card.style.paddingLeft = 10; card.style.paddingRight = 10;
            card.style.paddingTop = 6; card.style.paddingBottom = 6;
            card.style.display = DisplayStyle.None;
            root.Add(card);
            return card;
        }

        static void Show(VisualElement element, Vector2 at)
        {
            if (_owner != element || element.panel == null) return;
            VisualElement root = element.panel.visualTree;
            Label card = Card(root);
            _card = card;
            card.text = element.tooltip;
            card.BringToFront();
            // The card sits under the pointer and stays inside the screen.
            Rect screen = root.worldBound;
            float x = Mathf.Clamp(at.x + 12f, 8f, Mathf.Max(8f, screen.width - MaxWidth - 8f));
            float y = at.y + 22f;
            if (y > screen.height - 90f) y = at.y - 70f;
            card.style.left = x;
            card.style.top = y;
            card.style.display = DisplayStyle.Flex;
            Shown = card.text;
        }

        static void Hide(VisualElement element)
        {
            if (_owner != element) return;
            _pending?.Pause();
            _pending = null;
            _owner = null;
            Shown = "";
            if (_card != null) _card.style.display = DisplayStyle.None;
        }
    }
}
