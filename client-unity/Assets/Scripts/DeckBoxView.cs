// One box per tile. Meshes project into the existing canvas, so scroll masks, card art
// loading and the menu's input targets work without a camera or render texture per deck.
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Planes
{
    public sealed class DeckBoxView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler
    {
        public const float OpenSeconds = .40f, CloseSeconds = .267f;
        readonly DeckSurface[] layers = new DeckSurface[7];
        RectTransform model;
        Image halo;
        float phase;
        bool hover, focus, selected, dim;
        Texture portrait;

        public static void Attach(Component target, Transform parent, float x, float y, float size,
                                  string card, string set, bool selected = false, bool dim = false)
        {
            var view = target.gameObject.AddComponent<DeckBoxView>();
            view.selected = selected;
            view.dim = dim;
            view.model = UIKit.Rect("DeckBox", parent).Place(x, y, 280, 280);
            view.model.localScale = Vector3.one * (size / 280f);
            view.halo = MenuKit.Halo(view.model, Color.white, 20);
            view.halo.gameObject.SetActive(true);
            for (int i = 0; i < view.layers.Length; ++i)
            {
                var surface = UIKit.Rect(((DeckSurface.Part)i).ToString(), view.model).Fill().gameObject.AddComponent<DeckSurface>();
                surface.raycastTarget = false;
                surface.part = (DeckSurface.Part)i;
                view.layers[i] = surface;
            }
            view.portrait = AiSetup.Portrait(Profile.Data.Avatar, 90);
            var sleeve = ArtSlots.Texture(Profile.SleeveKey) ?? Resources.Load<Texture2D>("UI/cardback");
            view.layers[(int)DeckSurface.Part.Cards].texture = sleeve;
            view.Cover(sleeve);
            view.Draw();
            if (!string.IsNullOrEmpty(card) && CardImages.Instance != null)
                CardImages.Instance.Request(card, set, tex => { if (view && tex) view.Cover(tex); }, "art_crop");
        }

        void Cover(Texture art)
        {
            layers[(int)DeckSurface.Part.Cap].texture = art;
            layers[(int)DeckSurface.Part.Pocket].texture = art;
            layers[(int)DeckSurface.Part.Hero].texture = portrait ? portrait : art;
        }

        public bool CanClose => !selected && phase > .55f;

        /// <summary>Selected boxes stay open and glow brighter. Set when the selection moves without the grid
        /// being built again.</summary>
        public bool Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; if (model && layers[6]) Draw(); }
        }

        public void OnPointerEnter(PointerEventData e) { hover = true; }
        public void OnPointerExit(PointerEventData e) { hover = false; }
        public void OnSelect(BaseEventData e) { focus = !(e is PointerEventData); }
        public void OnDeselect(BaseEventData e) { focus = false; }
        void OnDisable() { focus = hover = false; phase = 0; if (model && layers[6]) Draw(); }

        public static float Advance(float current, bool opening, float dt)
        {
            return Mathf.MoveTowards(current, opening ? 1 : 0, dt / (opening ? OpenSeconds : CloseSeconds));
        }

        void Update()
        {
            float next = Advance(phase, hover || focus || selected, Time.unscaledDeltaTime);
            if (next == phase) return;
            phase = next;
            Draw();
        }

        void Draw()
        {
            float v = Mathf.SmoothStep(0, 1, phase * 2f);
            halo.rectTransform.Place(0, -26 + 26*v, 297, 235 + 60*v);
            halo.color = new Color(.14f, .56f, 1f, v * (selected ? .98f : .72f));
            for (int i = 0; i < layers.Length; ++i)
            {
                var layer = layers[i];
                layer.phase = phase;
                layer.color = dim ? new Color(.57f,.57f,.6f,1) : Color.white;
                layer.SetVerticesDirty();
            }
        }
    }
}
