// The little card over each extra player's forklift in the lobby: hat, color and ready, or how to join.
using System.Linq;
using Aggro.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SplitCrew
{
    static class Cards
    {
        class Card
        {
            public RectTransform T; public Image Bg, Swatch; public TextMeshProUGUI Hat, Foot; public Image[] Arrows; public GameObject Choices;
        }
        static readonly Card[] _c = new Card[Crew.Max];
        const float W = 300, Tall = 90, Low = 42;

        public static void Hide() { foreach (var c in _c) if (c != null && c.T != null && c.T.gameObject.activeSelf) c.T.gameObject.SetActive(false); }
        public static RectTransform Of(int slot) { return _c[slot] == null || _c[slot].T == null || !_c[slot].T.gameObject.activeInHierarchy ? null : _c[slot].T; }
        public static string FootText(int slot) { return Of(slot) == null ? "" : _c[slot].Foot.text; }

        public static void Tick()
        {
            if (!SplitUi.I.Ready) return;
            // Cards belong to the lobby itself, not on top of the pause menu or the splitscreen panel.
            if (!Lobby.HasControl || SplitUi.I.IsOpen) { Hide(); return; }
            var next = Crew.NextFree();
            for (int s = 1; s < Crew.Max; s++)
            {
                var g = Crew.G[s]; var pad = Pads.Of[s];
                string offer = g.Parked || g != next || g.Wanted ? null
                    : Crew.HasSpareController ? "Press <color=#F38B4A>START</color> to join"
                    : Pads.Usable().Length == 1 && !Crew.AnyIn ? "<color=#F38B4A>F8</color>: keyboard for player 1,\ncontroller for player 2" : null;
                bool show = (g.Parked && pad != null) || offer != null;
                var spot = show ? Lobby.Spot(s) : null;
                if (spot == null) { if (_c[s] != null && _c[s].T != null) _c[s].T.gameObject.SetActive(false); continue; }
                var c = _c[s] == null || _c[s].T == null ? _c[s] = Make(s) : _c[s];
                c.T.gameObject.SetActive(true);
                bool ready = Together.Ready(s), choose = g.Parked && !ready;
                c.Choices.SetActive(choose);
                if (choose)
                {
                    var col = Palette.At(Crew.Color(s)); c.Swatch.color = col;
                    string hat = Hats.Label(g); if (c.Hat.text != hat) c.Hat.text = hat;
                    bool many = Hats.Count(g) > 1; c.Arrows[0].enabled = c.Arrows[1].enabled = many;
                    Light(c.Arrows[0], pad.dpad.left.isPressed || pad.leftStick.left.isPressed); Light(c.Arrows[1], pad.dpad.right.isPressed || pad.leftStick.right.isPressed);
                    Light(c.Arrows[2], pad.dpad.up.isPressed || pad.leftStick.up.isPressed); Light(c.Arrows[3], pad.dpad.down.isPressed || pad.leftStick.down.isPressed);
                }
                string foot = offer ?? (ready ? "<color=#5FA84A>Ready!</color>  <size=80%>" + Button(pad.buttonEast) + ": change</size>" : "<color=#F38B4A>" + Button(pad.buttonSouth) + "</color>: ready");
                if (c.Foot.text != foot) c.Foot.text = foot;
                bool two = foot.IndexOf('\n') >= 0;
                // With the choices showing, ready shares the color's line.
                c.Foot.rectTransform.offsetMin = new Vector2(choose ? W / 2 : 0, 0); c.Foot.rectTransform.offsetMax = new Vector2(choose ? -8 : 0, two ? Low + 34 : Low); c.Foot.fontSize = choose ? 25 : 26;
                c.T.sizeDelta = new Vector2(choose ? W : c.Foot.preferredWidth + 44, choose ? Tall : two ? Low + 34 : Low);
                Place(c.T, spot, g.Parked);
            }
        }

        // "A" on an Xbox controller, "Cross" on a PlayStation one.
        static string Button(UnityEngine.InputSystem.Controls.ButtonControl b) { return string.IsNullOrEmpty(b.shortDisplayName) ? b.displayName : b.shortDisplayName; }
        static void Light(Image i, bool on) { i.color = on ? SplitUi.Orange : SplitUi.Ink; }

        // Just above the name tag; the invitation lies in the empty spot.
        static void Place(RectTransform t, LobbyPlayer spot, bool parked)
        {
            var cam = GameUtil.mainCamera; if (cam == null) return;
            var tag = parked ? spot.GetComponentInChildren<NamePlateHandler>(true) : null;
            if (tag != null && _lift == 0) { var ui = tag.namePlatePrefab.GetComponent<NamePlateUI>(); _lift = ui.offset; }
            var v = cam.WorldToViewportPoint(tag != null ? tag.playerUITransform.position + Vector3.up * _lift : spot.transform.position + Vector3.up * 1.4f); var root = ((RectTransform)t.parent).rect;
            var p = new Vector2((v.x - .5f) * root.width, (v.y - .5f) * root.height + (parked ? 22 : 0)); var half = t.sizeDelta / 2;
            t.pivot = new Vector2(.5f, parked ? 0 : .5f);
            float below = parked ? 0 : half.y, above = parked ? t.sizeDelta.y : half.y;
            t.anchoredPosition = new Vector2(Mathf.Clamp(p.x, root.xMin + half.x + 12, root.xMax - half.x - 12), Mathf.Clamp(p.y, root.yMin + below + 12, root.yMax - above - 4));
        }

        static Card Make(int slot)
        {
            var ui = SplitUi.I; var c = new Card();
            c.Bg = ui.Box(ui.Root, "Card P" + (slot + 1), new Color(SplitUi.Paper.r, SplitUi.Paper.g, SplitUi.Paper.b, .95f), new Vector2(W, Tall)); c.T = c.Bg.rectTransform; c.T.SetAsFirstSibling();
            c.Choices = new GameObject("Choices", typeof(RectTransform)); c.Choices.transform.SetParent(c.T, false); SplitUi.Stretch((RectTransform)c.Choices.transform, 0, 0);
            c.Hat = ui.Label(c.Choices.transform, "", ui.Head, 28, TextAlignmentOptions.Center); c.Hat.color = SplitUi.Ink; Row(c.Hat.rectTransform, -4, 40); c.Hat.enableAutoSizing = true; c.Hat.fontSizeMin = 16; c.Hat.fontSizeMax = 28;
            c.Hat.rectTransform.offsetMin = new Vector2(46, c.Hat.rectTransform.offsetMin.y); c.Hat.rectTransform.offsetMax = new Vector2(-46, c.Hat.rectTransform.offsetMax.y);
            c.Swatch = ui.Box(c.Choices.transform, "Color", Color.white, new Vector2(62, 30)); var r = c.Swatch.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, 1); r.anchoredPosition = new Vector2(-72, -65);
            c.Arrows = new[] { Arrow(c, 90, new Vector2(-W / 2 + 26, -25)), Arrow(c, -90, new Vector2(W / 2 - 26, -25)), Arrow(c, 0, new Vector2(-W / 2 + 26, -65)), Arrow(c, 180, new Vector2(-19, -65)) };
            c.Foot = ui.Label(c.T, "", ui.Head, 28, TextAlignmentOptions.Center); c.Foot.color = SplitUi.Ink;
            r = c.Foot.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = new Vector2(1, 0); r.pivot = new Vector2(.5f, 0); r.sizeDelta = new Vector2(0, Low); r.anchoredPosition = Vector2.zero;
            return c;
        }

        static void Row(RectTransform r, float y, float h) { r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, 1); r.sizeDelta = new Vector2(0, h); r.anchoredPosition = new Vector2(0, y); }

        static Image Arrow(Card c, float turn, Vector2 at)
        {
            var i = SplitUi.I.Box(c.Choices.transform, "Arrow", SplitUi.Ink, new Vector2(26, 26)); i.sprite = Triangle(); i.type = Image.Type.Simple;
            var r = i.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, 1); r.anchoredPosition = at; r.localEulerAngles = new Vector3(0, 0, turn); return i;
        }

        static float _lift;
        static Sprite _tri;
        static Sprite Triangle()
        {
            if (_tri != null) return _tri;
            const int n = 48; var t = new Texture2D(n, n, TextureFormat.RGBA32, false); t.hideFlags = HideFlags.HideAndDontSave;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                // Pointing up, with a soft edge.
                float half = (n - 8 - y) * .58f, d = Mathf.Min(half - Mathf.Abs(x + .5f - n / 2f), y - 6);
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(d + .5f)));
            }
            t.Apply(); _tri = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f)); _tri.hideFlags = HideFlags.HideAndDontSave; return _tri;
        }
    }
}
