using System.Collections.Generic;
using NonsenseMenu.Menu;
using UnityEngine;

namespace NonsenseMenu.UI
{
    internal sealed partial class NonsenseWindow
    {
        /// <summary>
        /// Every clickable thing the controller highlight can move to, as
        /// screen rects. Skips hidden rows, rows scrolled out of the content
        /// area and rows covered by a popup (the same test as a mouse click).
        /// </summary>
        internal void PadNavTargets(List<Rect> output)
        {
            for (int i = 0; i < Interactables.Count; i++)
            {
                NonsenseInteractable it = Interactables[i];
                if (it == null || it.Rect == null || !it.Enabled || !it.IsAlive) continue;
                if (it.Click == null && it.Press == null && it.DragWorld == null) continue;
                Vector3 centre = it.Rect.TransformPoint(it.Rect.rect.center);
                if (it.Group == NonsenseLayerGroup.Content && !InsideViewport(centre)) continue;
                if (!ReferenceEquals(HitTest(centre), it)) continue;
                Rect r = PadNav.ScreenRect(it.Rect, _canvas);
                if (r.width < 2f || r.height < 2f) continue;
                output.Add(r);
            }
        }
    }
}
