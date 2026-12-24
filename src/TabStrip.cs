using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Wisp
{
    // Lays tabs out in a row. They shrink as more open, and the row slides so the current one is always in view.
    class TabStrip : Panel
    {
        public UIElement Current;      // the tab in front
        public bool Wide;              // the tab in front also holds the address bar
        double[] at = new double[0], size = new double[0];

        protected override Size MeasureOverride(Size room)
        {
            var w = double.IsInfinity(room.Width) ? 1200 : room.Width; var h = 0.0;
            var tabs = InternalChildren.Cast<UIElement>().ToList(); if (tabs.Count == 0) return new Size(0, 0);
            var plus = tabs[tabs.Count - 1]; plus.Measure(new Size(40, room.Height));
            var n = tabs.Count - 1; var left = w - 40 - 4 * n; var front = 0.0;
            if (Wide && n > 0) { front = Math.Max(260, Math.Min(640, left - (n - 1) * 120)); left -= front; }
            var others = Wide ? n - 1 : n; var each = others > 0 ? Math.Max(46, Math.Min(218, left / others)) : 0;
            at = new double[tabs.Count]; size = new double[tabs.Count]; var x = 0.0;
            for (var i = 0; i < tabs.Count; i++)
            {
                size[i] = i == n ? 36 : Wide && tabs[i] == Current ? front : each; at[i] = x; x += size[i] + 4;
                tabs[i].Measure(new Size(size[i], room.Height)); h = Math.Max(h, tabs[i].DesiredSize.Height);
            }
            var c = tabs.IndexOf(Current); var slide = c < 0 || x <= w ? 0 : Math.Min(x - w, Math.Max(0, at[c] + size[c] - w + 90));
            for (var i = 0; i < at.Length; i++) at[i] -= slide;
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size room)
        {
            for (var i = 0; i < InternalChildren.Count && i < at.Length; i++)
            { var c = InternalChildren[i]; c.Arrange(new Rect(at[i], (room.Height - c.DesiredSize.Height) / 2, size[i], c.DesiredSize.Height)); }
            return room;
        }
    }
}
