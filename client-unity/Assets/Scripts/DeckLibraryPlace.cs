// Battle for the Planes - the Decks page's sense of place: which deck the action bar works on, and where the
// player was (scroll position, keyboard focus, selection) so the page can come back to it after the deck
// editor closes or the engine sends the deck list again. The rules here are plain functions so the checks in
// Assets/Editor/CheckDeckLibrary.cs can run them without a scene.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Planes
{
    /// <summary>Where the player was on the Decks page, by deck id rather than by object or pixel, so it
    /// survives the grid being built again.</summary>
    public sealed class LibraryPlace
    {
        /// <summary>The tile at the top of the scroll view and how many pixels of it were scrolled past.</summary>
        public string TopId;
        public int TopIndex = -1;
        public float TopOffset;
        /// <summary>The tile that had keyboard focus (or -1), else the control that had it ("edit", "use"...).</summary>
        public string FocusId;
        public int FocusIndex = -1;
        public string FocusControl;
        /// <summary>The selected deck when the place was taken, and where its tile stood.</summary>
        public string SelectedId;
        public int SelectedIndex = -1;
        /// <summary>A deck the editor saved under a new id (a copy, a rename, a new deck), and when the editor closed.</summary>
        public string SavedId;
        public float Since;
    }

    public static class DeckLibraryRules
    {
        /// <summary>The id the "New deck" tile goes by in the order of tiles (it is always first).</summary>
        public const string NewTile = "+new";

        /// <summary>The deck the action bar may act on: the selection, but only while it is one of the decks on
        /// show. A deck hidden by the search or the color filter is never a target.</summary>
        public static string ActionTarget(string selectedId, IEnumerable<string> visibleIds)
        {
            if (string.IsNullOrEmpty(selectedId) || visibleIds == null) return null;
            foreach (var id in visibleIds) if (id == selectedId) return selectedId;
            return null;
        }

        /// <summary>The index nearest to where something used to be, in a list that now holds count items (-1 if empty).</summary>
        public static int Nearest(int index, int count)
        {
            if (count <= 0) return -1;
            return Mathf.Clamp(index, 0, count - 1);
        }

        /// <summary>The first tile still showing at the top of the view: tops[i] is the distance from the top of
        /// the scrolled content to tile i's top edge, heights[i] its height. Returns its index (or -1) and how far
        /// the view has scrolled past its top edge.</summary>
        public static int TopAnchor(IList<float> tops, IList<float> heights, float scrollY, out float offset)
        {
            offset = 0;
            for (int i = 0; i < tops.Count; i++)
            {
                if (tops[i] + heights[i] <= scrollY) continue;
                offset = scrollY - tops[i];
                return i;
            }
            return -1;
        }

        /// <summary>The scroll position that puts a tile back where it was, inside what the content allows.</summary>
        public static float ScrollFor(float anchorTop, float offset, float contentHeight, float viewHeight)
        {
            return Mathf.Clamp(anchorTop + offset, 0, Mathf.Max(0, contentHeight - viewHeight));
        }

        /// <summary>The smallest scroll that shows a whole tile (top and height measured from the content's top).</summary>
        public static float ScrollToShow(float scrollY, float top, float height, float contentHeight, float viewHeight, float margin = 12)
        {
            float y = scrollY;
            if (top - margin < y) y = top - margin;
            else if (top + height + margin > y + viewHeight) y = top + height + margin - viewHeight;
            return Mathf.Clamp(y, 0, Mathf.Max(0, contentHeight - viewHeight));
        }

        /// <summary>Distance from the top of a scroll view's content to the top edge of one of its children.</summary>
        public static float TopOf(RectTransform child)
        {
            return -(child.localPosition.y + child.rect.yMax);
        }

        /// <summary>Scrolls a vertical scroll view so the whole of one of its content's children shows.</summary>
        public static void Reveal(ScrollRect scroll, RectTransform child)
        {
            if (scroll == null || child == null || scroll.content == null || scroll.viewport == null) return;
            var content = scroll.content;
            float y = ScrollToShow(content.anchoredPosition.y, TopOf(child), child.rect.height,
                                   content.rect.height, scroll.viewport.rect.height);
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, y);
            scroll.StopMovement();
        }
    }

    /// <summary>On a tile inside a scroll view: when the keyboard (not the mouse) moves the focus onto it, the
    /// view scrolls just enough to show it.</summary>
    public sealed class ScrollFollow : MonoBehaviour, ISelectHandler
    {
        public ScrollRect Scroll;

        public void OnSelect(BaseEventData e)
        {
            if (e is PointerEventData) return;
            DeckLibraryRules.Reveal(Scroll, transform as RectTransform);
        }
    }
}
