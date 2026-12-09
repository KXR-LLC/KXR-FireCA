using UnityEngine;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>
    /// The slide tab of a panel at the left or the right edge of the screen (docs/decisions.md, decision D51).
    /// A click on the tab slides the panel off the screen, and the tab stays on the screen. A second click slides
    /// the panel back. A panel that is off the screen keeps its content and its state.
    /// </summary>
    public static class UiSlide
    {
        public const string TabClass = "fc-slide-tab";
        public const string AwayClass = "fc-slide-away";
        const string RightClass = "fc-slide-tab--right";

        /// <summary>The name of the slide tab of a panel.</summary>
        public static string TabName(VisualElement panel) => panel.name + "-slide";

        /// <summary>Gives a panel a slide tab. rightEdge is true for a panel at the right edge of the screen.</summary>
        public static VisualElement Attach(VisualElement panel, bool rightEdge)
        {
            var tab = new VisualElement { name = TabName(panel) };
            tab.AddToClassList(TabClass);
            tab.AddToClassList(rightEdge ? RightClass : "fc-slide-tab--left");
            // The arrow points to where the panel goes.
            var icon = new UiIcon(rightEdge ? UiIcon.ChevronRight : UiIcon.ChevronLeft, 16f, UiStyle.DimText) { name = "slide-icon" };
            tab.Add(icon);
            tab.AddManipulator(new Clickable(() => Set(panel, !IsAway(panel))));
            UiTip.Set(tab, "Slides this panel off the screen. Select the tab again to bring the panel back.");
            panel.Add(tab);
            panel.AddToClassList("fc-slides");
            panel.RegisterCallback<GeometryChangedEvent>(e => Apply(panel));
            return tab;
        }

        /// <summary>True while the panel is off the screen.</summary>
        public static bool IsAway(VisualElement panel) => panel != null && panel.ClassListContains(AwayClass);

        /// <summary>Slides a panel off the screen or back.</summary>
        public static void Set(VisualElement panel, bool away)
        {
            if (panel == null || IsAway(panel) == away) return;
            panel.EnableInClassList(AwayClass, away);
            Apply(panel);
        }

        /// <summary>The distance on X by which a panel moves to leave the screen, pixels. Negative is to the left.</summary>
        public static float AwayOffset(VisualElement panel)
        {
            VisualElement tab = panel.Q<VisualElement>(TabName(panel));
            bool right = tab != null && tab.ClassListContains(RightClass);
            float parentWidth = panel.parent != null ? panel.parent.layout.width : 0f;
            // The tab hangs on the padding box of the panel, so the border of the panel stays on the screen with it.
            return right ? parentWidth - panel.layout.xMin - panel.resolvedStyle.borderLeftWidth : -(panel.layout.xMax - panel.resolvedStyle.borderRightWidth);
        }

        static void Apply(VisualElement panel)
        {
            bool away = IsAway(panel);
            float offset = away ? AwayOffset(panel) : 0f;
            if (float.IsNaN(offset)) offset = 0f;
            panel.style.translate = new Translate(offset, 0f);
            // The arrow turns to point back to the screen.
            VisualElement icon = panel.Q<VisualElement>(TabName(panel))?.Q<VisualElement>("slide-icon");
            if (icon != null) icon.style.rotate = new Rotate(away ? 180f : 0f);
        }
    }
}
