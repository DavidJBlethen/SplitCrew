// On-screen UI: a "Splitscreen" entry in the pause menu, a settings panel, and join/leave prompts.
using System;
using System.Collections.Generic;
using System.Linq;
using Aggro.Core;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace SplitCrew
{
    // While open, the panel sits on top of the game's own stack of input controllers, so the game
    // stops driving and menu input by itself and gets it back when the panel closes.
    class SplitUi : MonoBehaviour, IInputController
    {
        class Row
        {
            public string Label;
            public Func<string> Value;      // null = plain button
            public Action<int> Act;         // -1 / +1 for values, +1 for buttons
            public Func<bool> Enabled = () => true;
            public RectTransform Rect; public Image Bg; public TextMeshProUGUI Text, Val;
        }

        public static SplitUi I;
        public bool IsOpen { get; private set; }
        public int Selected { get { return _sel; } }

        public static readonly Color Paper = new Color32(255, 246, 233, 255), Ink = new Color32(58, 32, 44, 255), Orange = new Color32(243, 139, 74, 255),
            Tan = new Color32(232, 205, 150, 255), Line = new Color32(190, 225, 232, 255), Grey = new Color32(170, 155, 150, 255);

        static readonly System.Reflection.FieldInfo PauseSel = AccessTools.Field(typeof(GameMenuUI), "_prevSelectedGameObject");

        Canvas _canvas;
        GameObject _panel, _pill, _toast;
        TextMeshProUGUI _pillText, _toastText, _hint;
        Image _pillFill;
        RectTransform[] _view = new RectTransform[Crew.Max]; Image[] _viewBg = new Image[Crew.Max]; TextMeshProUGUI[] _viewText = new TextMeshProUGUI[Crew.Max];
        readonly List<Row> _rows = new List<Row>();
        TMP_FontAsset _head, _body;
        // For the lobby cards, which share this canvas.
        public bool Ready { get { return Build(); } }
        public Transform Root { get { return _canvas.transform; } }
        public TMP_FontAsset Head { get { return _head; } }
        Sprite _round;
        int _sel, _openedAt, _closeAt = -1;
        readonly bool[] _hadPad = new bool[Crew.Max];
        // Whose color, name or place is being changed.
        int _who = 1;
        float _toastUntil, _nextScan, _offered;
        string _phase;
        GameMenuUI _pause;
        ShiftManager _shift;
        Vector2 _mouse;
        Action _afterClose;

        void Awake() { I = this; }

        // ---- input controller -------------------------------------------------------------

        public void OnInputControlGained() { AggroInputManager.DisableUIModule(); }
        public void OnInputControlLost() { }

        public void Open()
        {
            if (IsOpen || !Build()) return;
            MakeRows();
            IsOpen = true; _openedAt = Time.frameCount; _closeAt = -1; _afterClose = null;
            Select(0);
            _panel.SetActive(true);
            AggroInputManager.PushController(this);
        }

        // Handing control back waits a frame, so the button that closed the panel is not also seen by the menu below.
        public void Close(Action then)
        {
            if (!IsOpen || _closeAt >= 0) return;
            _afterClose = then; _closeAt = Time.frameCount + 2;
            _panel.SetActive(false);
        }

        // ---- per frame --------------------------------------------------------------------

        void Update()
        {
            try
            {
                if (AggroInputManager.input == null) return;
                if (Time.unscaledTime >= _nextScan) { _nextScan = Time.unscaledTime + 0.25f; Scan(); }
                if (IsOpen) TickPanel();
                else if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame && CanOpen()) Open();
                TickPrompts();
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
        }

        bool CanOpen()
        {
            return Session.Active && (AggroInputManager.isPlayerInControl || Lobby.HasControl || (_pause != null && AggroInputManager.HasControl(_pause)));
        }

        void Scan()
        {
            _shift = FindObjectOfType<ShiftManager>();
            var pause = FindObjectOfType<GameMenuUI>();
            if (pause != null && pause != _pause && Session.Active) AddToPause(pause);
            _pause = pause;
        }

        void TickPanel()
        {
            if (_closeAt >= 0)
            {
                if (Time.frameCount < _closeAt) return;
                IsOpen = false;
                AggroInputManager.RemoveController(this);
                var then = _afterClose; _afterClose = null;
                if (then != null) then();
                return;
            }
            // The scene changed underneath us and took the controller stack with it.
            if (!AggroInputManager.IsControllerInStack(this)) { IsOpen = false; EndTyping(false); _panel.SetActive(false); return; }
            Refresh();
            if (!AggroInputManager.HasControl(this) || Time.frameCount <= _openedAt + 1) return;

            var k = Keyboard.current;
            if (_typing != null) { TickTyping(k); return; }
            if (Hit(k == null ? null : k.upArrowKey, g => g.dpad.up, g => g.leftStick.up)) Step(-1);
            else if (Hit(k == null ? null : k.downArrowKey, g => g.dpad.down, g => g.leftStick.down)) Step(1);
            else if (Hit(k == null ? null : k.leftArrowKey, g => g.dpad.left, g => g.leftStick.left)) Act(-1, false);
            else if (Hit(k == null ? null : k.rightArrowKey, g => g.dpad.right, g => g.leftStick.right)) Act(1, false);
            else if (Hit(k == null ? null : k.enterKey, g => g.buttonSouth, null)) Act(1, true);
            else if (Hit(k == null ? null : k.escapeKey, g => g.buttonEast, null) || (k != null && k.f9Key.wasPressedThisFrame)) Close(null);
            else TickMouse();
        }

        static bool Hit(ButtonControl key, Func<Gamepad, ButtonControl> a, Func<Gamepad, ButtonControl> b)
        {
            if (key != null && key.wasPressedThisFrame) return true;
            foreach (var g in Pads.Usable()) if (a(g).wasPressedThisFrame || (b != null && b(g).wasPressedThisFrame)) return true;
            return false;
        }

        void TickMouse()
        {
            var m = Mouse.current; if (m == null) return;
            var p = m.position.ReadValue();
            bool moved = (p - _mouse).sqrMagnitude > 1f, click = m.leftButton.wasPressedThisFrame; _mouse = p;
            if (!moved && !click) return;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint(_rows[i].Rect, p, null)) continue;
                if (_rows[i].Enabled()) Select(i);
                if (click)
                {
                    Vector2 at; RectTransformUtility.ScreenPointToLocalPointInRectangle(_rows[i].Rect, p, null, out at);
                    // The value sits in the right part of the row; clicking its left arrow steps back.
                    bool back = _rows[i].Value != null && at.x > 0f && at.x < _rows[i].Rect.rect.width * 0.18f;
                    Act(back ? -1 : 1, true);
                }
                return;
            }
        }

        void Step(int d)
        {
            for (int n = 1; n <= _rows.Count; n++)
            {
                int i = ((_sel + d * n) % _rows.Count + _rows.Count) % _rows.Count;
                if (_rows[i].Enabled()) { Select(i); return; }
            }
        }

        void Select(int i) { _sel = i; }

        void Act(int dir, bool confirm)
        {
            var r = _rows[_sel];
            if (!r.Enabled() || (r.Value == null && !confirm)) return;
            r.Act(dir);
        }

        // ---- typing a name ----------------------------------------------------------------

        string _typing; int _typedAt;

        void StartTyping()
        {
            if (Keyboard.current == null) return;
            _typing = Plugin.Names[_who].Value; _typedAt = Time.frameCount; Keyboard.current.onTextInput += Typed;
        }

        void Typed(char c)
        {
            // "<" would be read as formatting.
            if (_typing != null && Time.frameCount > _typedAt && !char.IsControl(c) && c != '<' && c != '>' && _typing.Length < 14 && _head.HasCharacter(c, true)) _typing += c;
        }

        void TickTyping(Keyboard k)
        {
            if (Time.frameCount <= _typedAt + 1) return;
            if (k == null || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || Hit(null, g => g.buttonSouth, null)) EndTyping(true);
            else if (k.escapeKey.wasPressedThisFrame || Hit(null, g => g.buttonEast, null)) EndTyping(false);
            else if (k.backspaceKey.wasPressedThisFrame && _typing.Length > 0) _typing = _typing.Substring(0, _typing.Length - 1);
        }

        void EndTyping(bool keep)
        {
            if (_typing == null) return;
            if (Keyboard.current != null) Keyboard.current.onTextInput -= Typed;
            if (keep) { Plugin.Names[_who].Value = _typing.Trim(); Crew.G[_who].ApplyName(); }
            _typing = null;
        }

        // ---- rows -------------------------------------------------------------------------

        void MakeRows()
        {
            foreach (var r in _rows) Destroy(r.Rect.gameObject);
            _rows.Clear();
            Add("Player 1", () => Plugin.P1Keyboard.Value ? "Keyboard" : "Controller", d => Plugin.P1Keyboard.Value = !Plugin.P1Keyboard.Value, null);
            Add("Swap controllers", () => Order(), d => { int n = Mathf.Max(1, Pads.Usable().Length); Plugin.Turn.Value = ((Plugin.Turn.Value + d) % n + n) % n; }, () => Pads.Usable().Length > 1);
            Add("Split", () => Shown().Count > 3 ? "Grid" : Plugin.Stacked.Value ? "Top / bottom" : "Side by side", d => Plugin.Stacked.Value = !Plugin.Stacked.Value, () => Shown().Count < 4);
            Add("Set up", () => "Player " + (_who + 1), d => { int n = Crew.Max - 1; _who = 1 + ((_who - 1 + d) % n + n) % n; }, null);
            Add("Color", () => "Color " + (Crew.Color(_who) + 1), d =>
            {
                Plugin.Colors[_who].Value = Crew.NextColor(_who, d);
                Crew.ApplyColors();
            }, () => Palette.Count > 1);
            Add("Name", () => _typing != null ? _typing + (Time.unscaledTime % 1f < .5f ? "_" : " ") : Crew.G[_who].Name, d => StartTyping(), () => Keyboard.current != null);
            Add("Joins", null, d => { var g = Crew.G[_who]; if (g.In) g.Leave(); else g.Join(); }, () => Crew.G[_who].In || (Pads.Of[_who] != null && (Crew.CanSpawn() || Lobby.Open)));
            Add("Back", null, d => Close(null), null);
            for (int i = 0; i < _rows.Count; i++) _rows[i].Rect.anchoredPosition = new Vector2(0, Rows0 - i * RowH);
        }

        const float Rows0 = -384, RowH = 55;

        static string Order()
        {
            int n = Pads.Usable().Length, t = n == 0 ? 0 : (Plugin.Turn.Value % n + n) % n;
            return t == 0 ? "Normal" : n == 2 ? "Swapped" : "Moved by " + t;
        }

        // Who the preview shows: everybody playing, and always at least a place for player 2.
        List<int> Shown()
        {
            var l = Enumerable.Range(0, Crew.Max).Where(s => s < 2 || Crew.IsAlive(s) || Crew.G[s].Parked).ToList();
            return l;
        }

        void Add(string label, Func<string> value, Action<int> act, Func<bool> enabled)
        {
            var r = new Row { Label = label, Value = value, Act = act };
            if (enabled != null) r.Enabled = enabled;
            r.Bg = Box(_panel.transform, "Row " + label, Orange, new Vector2(820, 52));
            r.Rect = r.Bg.rectTransform; Top(r.Rect);
            r.Text = Label(r.Rect, label, _head, 36, value == null ? TextAlignmentOptions.Center : TextAlignmentOptions.Left);
            Stretch(r.Text.rectTransform, 30, 0);
            if (value != null)
            {
                r.Val = Label(r.Rect, "", _head, 34, TextAlignmentOptions.Center);
                var v = r.Val.rectTransform; v.anchorMin = new Vector2(0.5f, 0); v.anchorMax = Vector2.one; v.offsetMin = Vector2.zero; v.offsetMax = new Vector2(-10, 0);
            }
            _rows.Add(r);
        }

        void Refresh()
        {
            if (!_rows[_sel].Enabled()) Step(1);
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i]; bool on = r.Enabled(), sel = i == _sel;
                r.Bg.color = sel ? Orange : new Color(0, 0, 0, 0);
                var c = !on ? Grey : sel ? Paper : Ink;
                r.Text.color = c;
                if (r.Label == "Joins") r.Text.text = (Crew.G[_who].In ? "Remove player " : "Add player ") + (_who + 1);
                if (r.Val == null) continue;
                r.Val.color = c; r.Val.text = sel && r.Label != "Name" ? "<  " + r.Value() + "  >" : r.Value();
            }

            // Preview: which part of the screen and which device each player has. A part lights up while its device is in use.
            var shown = Shown(); var areas = View.Layout(shown.Count, Plugin.Stacked.Value);
            for (int i = 0; i < Crew.Max; i++)
            {
                int at = shown.IndexOf(i); _view[i].gameObject.SetActive(at >= 0); if (at < 0) continue;
                _view[i].anchorMin = areas[at].min; _view[i].anchorMax = areas[at].max;
                var pad = Pads.Of[i];
                bool kb = i == 0 && (Plugin.P1Keyboard.Value || pad == null);
                bool busy = kb ? Keyboard.current != null && Keyboard.current.anyKey.isPressed : pad != null && Busy(pad);
                var col = i == 0 ? Palette.P1() : Palette.At(Crew.Color(i));
                if (i > 0 && pad == null) col = Grey;
                _viewBg[i].color = busy ? Color.Lerp(col, Color.white, 0.55f) : col;
                _viewText[i].fontSize = areas[at].width * areas[at].height < .3f ? 24 : 30;
                _viewText[i].text = (i == 0 ? "PLAYER 1" : Crew.G[i].Name.ToUpper()) + "\n<size=70%>" + (kb ? "Keyboard" : pad == null ? "No controller" : Short(pad.displayName)) + "</size>";
                _viewText[i].color = Luma(_viewBg[i].color) > 0.5f ? Ink : Paper;
            }
            _hint.text = _typing != null ? "Type a name, then Enter. Empty = Player " + (_who + 1) + "."
                : _rows[_sel].Label == "Name" ? "Press Enter or A, then type on the keyboard."
                : Pads.P2 == null
                ? (Pads.Usable().Length == 1 ? "Connect a second controller, or set player 1 to Keyboard." : "Connect a controller for player 2.")
                : "Press a button on a controller to see whose it is.";
        }

        static string Short(string s) { return s.Length > 22 ? s.Substring(0, 21) + "." : s; }
        static float Luma(Color c) { return c.r * .3f + c.g * .59f + c.b * .11f; }
        static bool Busy(Gamepad g)
        {
            return g.leftStick.ReadValue().magnitude > .4f || g.rightStick.ReadValue().magnitude > .4f || g.allControls.OfType<ButtonControl>().Any(b => !b.synthetic && b.isPressed);
        }

        // ---- prompts ----------------------------------------------------------------------

        void TickPrompts()
        {
            for (int s = 1; s < Crew.Max; s++)
            {
                bool has = Pads.Of[s] != null;
                if (has != _hadPad[s]) { _hadPad[s] = has; if (!has && Crew.G[s].In) Toast(Crew.G[s].Name + "'s controller disconnected"); }
            }
            if (_toast != null) _toast.SetActive(Time.unscaledTime < _toastUntil && !IsOpen);

            string text = null; float fill = 0;
            var leaving = Crew.Guests.FirstOrDefault(g => g.LeaveHeld > 0.15f); var next = Crew.NextFree();
            if (!IsOpen && leaving != null) { text = Crew.AliveCount > 1 ? leaving.Name + ": keep holding to leave" : "Keep holding to leave"; fill = leaving.LeaveHeld; }
            else if (!IsOpen && next != null && !next.Wanted && AggroInputManager.input.Game.enabled && AggroInputManager.isPlayerInControl && Crew.CanSpawn())
            {
                string phase = _shift == null ? "" : _shift.GetShiftPhase().ToString();
                if (phase != _phase) { _phase = phase; _offered = 0; }
                // For people already playing together it stays up in the break room; otherwise only a few seconds.
                if (Crew.HasSpareController && ((phase == "BreakRoom" && Crew.AnyAlive) || (_offered += Time.unscaledDeltaTime) < 8f)) text = next.Name + ": press <color=#F38B4A>START</color> to join";
            }
            if (text != null && !Build()) return;
            if (_pill == null) return;
            _pill.SetActive(text != null);
            if (text == null) return;
            _pillText.text = text;
            ((RectTransform)_pill.transform).sizeDelta = new Vector2(_pillText.preferredWidth + 70, 58);
            _pillFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(fill), 1);
            _pillFill.enabled = fill > 0.05f;
        }

        public void Toast(string s)
        {
            if (!Build()) return;
            _toastText.text = s; _toastUntil = Time.unscaledTime + 2.5f;
            ((RectTransform)_toast.transform).sizeDelta = new Vector2(_toastText.preferredWidth + 80, 70);
        }

        public string PromptText { get { return _pill != null && _pill.activeSelf ? _pillText.text : ""; } }

        // ---- menu entries -----------------------------------------------------------------

        // The game moves the paperclip that marks the chosen entry only for entries of its own, so ours does it itself.
        class Injected : MonoBehaviour
        {
            static readonly System.Reflection.MethodInfo Mark = AccessTools.Method(typeof(EnableOnSelectUI), "OnUpdatePresentation");
            EnableOnSelectUI _clip;
            void Awake() { _clip = GetComponent<EnableOnSelectUI>(); }
            void Update() { if (_clip != null && UnityEngine.EventSystems.EventSystem.current != null) Mark.Invoke(_clip, null); }
        }

        void AddToPause(GameMenuUI menu)
        {
            var opt = ((GameObject)AccessTools.Field(typeof(GameMenuUI), "optionButton").GetValue(menu));
            var src = opt == null ? null : opt.GetComponent<Button>();
            if (src == null || src.transform.parent.GetComponentInChildren<Injected>(true) != null) return;
            Button b = null;
            b = Clone(src, src.transform.GetSiblingIndex() + 1, () => { PauseSel.SetValue(menu, b.gameObject); Open(); });
        }

        static Button Clone(Button src, int index, UnityEngine.Events.UnityAction click)
        {
            var go = Instantiate(src.gameObject, src.transform.parent);
            go.name = "Splitscreen"; go.AddComponent<Injected>();
            go.transform.SetSiblingIndex(index);
            foreach (var l in go.GetComponentsInChildren<LocalizedText>(true)) DestroyImmediate(l);
            var t = go.GetComponentInChildren<TMP_Text>(true); t.text = "SPLITSCREEN";
            var b = go.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent(); b.onClick.AddListener(click);
            b.interactable = true;
            Plugin.Log.LogInfo("Menu entry added next to " + src.name + " (navigation " + src.navigation.mode + ")");
            if (src.navigation.mode == Navigation.Mode.Explicit)
            {
                // Hand-wired list: put the new entry between its neighbours.
                var up = go.transform.parent.GetChild(index - 1).GetComponent<Selectable>();
                var down = index + 1 < go.transform.parent.childCount ? go.transform.parent.GetChild(index + 1).GetComponent<Selectable>() : null;
                var n = src.navigation; n.selectOnUp = up; n.selectOnDown = down; b.navigation = n;
                if (up != null) { n = up.navigation; n.selectOnDown = b; up.navigation = n; }
                if (down != null) { n = down.navigation; n.selectOnUp = b; down.navigation = n; }
            }
            return b;
        }

        // ---- building ---------------------------------------------------------------------

        bool Build()
        {
            if (_canvas != null) return true;
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            _head = fonts.FirstOrDefault(f => f.name.StartsWith("ChelseaMarket"));
            _body = fonts.FirstOrDefault(f => f.name.StartsWith("Pangolin")) ?? _head;
            if (_head == null) return false;
            _round = Rounded();

            var go = new GameObject("SplitCrew UI");
            DontDestroyOnLoad(go);
            _canvas = go.AddComponent<Canvas>(); _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 1000; // just under the game's fade to black (1005)
            var s = go.AddComponent<CanvasScaler>(); s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080);
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var pill = Box(go.transform, "Prompt", new Color(Ink.r, Ink.g, Ink.b, .88f), new Vector2(600, 58)); _pill = pill.gameObject;
            var p = pill.rectTransform; p.anchorMin = p.anchorMax = new Vector2(.5f, 0); p.pivot = new Vector2(.5f, 0); p.anchoredPosition = new Vector2(0, 150);
            _pillFill = Box(p, "Fill", Orange, Vector2.zero); Stretch(_pillFill.rectTransform, 0, 0);
            _pillText = Label(p, "", _body, 32, TextAlignmentOptions.Center); Stretch(_pillText.rectTransform, 0, 0);
            _pill.SetActive(false);

            var toast = Box(go.transform, "Toast", Orange, new Vector2(500, 70)); _toast = toast.gameObject;
            p = toast.rectTransform; p.anchorMin = p.anchorMax = p.pivot = new Vector2(.5f, 1); p.anchoredPosition = new Vector2(0, -170);
            _toastText = Label(p, "", _head, 38, TextAlignmentOptions.Center); _toastText.color = Paper; Stretch(_toastText.rectTransform, 0, 0);
            _toast.SetActive(false);

            _panel = new GameObject("Panel", typeof(RectTransform)); _panel.transform.SetParent(go.transform, false);
            var pr = (RectTransform)_panel.transform; pr.sizeDelta = new Vector2(940, 940);
            var dim = Box(pr, "Dim", new Color(0, 0, 0, .55f), new Vector2(6000, 6000)); dim.sprite = null;
            var back = Box(pr, "Clipboard", Tan, new Vector2(970, 970)); back.rectTransform.localEulerAngles = new Vector3(0, 0, 1.2f);
            Box(pr, "Paper", Paper, new Vector2(940, 940));
            for (int i = 0; i < 10; i++)
            {
                var l = Box(pr, "Line", Line, new Vector2(880, 3)); l.sprite = null; Top(l.rectTransform); l.rectTransform.anchoredPosition = new Vector2(0, Rows0 + 3 - i * RowH);
            }
            var h = Label(pr, "SPLITSCREEN", _head, 72, TextAlignmentOptions.Center); h.color = Orange;
            Top(h.rectTransform); h.rectTransform.sizeDelta = new Vector2(880, 90); h.rectTransform.anchoredPosition = new Vector2(0, -22);
            var frame = Box(pr, "Preview", Ink, new Vector2(420, 236)); Top(frame.rectTransform); frame.rectTransform.anchoredPosition = new Vector2(0, -122);
            var inner = new GameObject("Views", typeof(RectTransform)); inner.transform.SetParent(frame.transform, false); Stretch((RectTransform)inner.transform, 8, 8);
            for (int i = 0; i < Crew.Max; i++)
            {
                _viewBg[i] = Box(inner.transform, "P" + (i + 1), Orange, Vector2.zero); _view[i] = _viewBg[i].rectTransform;
                _view[i].offsetMin = new Vector2(3, 3); _view[i].offsetMax = new Vector2(-3, -3);
                _viewText[i] = Label(_view[i], "", _head, 30, TextAlignmentOptions.Center); Stretch(_viewText[i].rectTransform, 4, 0);
            }
            _hint = Label(pr, "", _body, 28, TextAlignmentOptions.Center); _hint.color = Ink;
            var hr = _hint.rectTransform; hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(.5f, 0); hr.sizeDelta = new Vector2(880, 40); hr.anchoredPosition = new Vector2(0, 18);
            _panel.SetActive(false);
            return true;
        }

        static void Top(RectTransform r) { r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, 1); }
        public static void Stretch(RectTransform r, float x, float y) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(x, y); r.offsetMax = new Vector2(-x, -y); }

        public Image Box(Transform parent, string name, Color c, Vector2 size)
        {
            var g = new GameObject(name, typeof(RectTransform)); g.transform.SetParent(parent, false);
            var i = g.AddComponent<Image>(); i.sprite = _round; i.type = Image.Type.Sliced; i.color = c; i.raycastTarget = false;
            i.rectTransform.sizeDelta = size; return i;
        }

        public TextMeshProUGUI Label(Transform parent, string s, TMP_FontAsset f, float size, TextAlignmentOptions a)
        {
            var g = new GameObject("Text", typeof(RectTransform)); g.transform.SetParent(parent, false);
            var t = g.AddComponent<TextMeshProUGUI>(); t.font = f; t.fontSize = size; t.alignment = a; t.text = s; t.color = Paper;
            t.raycastTarget = false; t.enableWordWrapping = false; return t;
        }

        static Sprite Rounded()
        {
            const int n = 48; const float r = 16f;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false); t.hideFlags = HideFlags.HideAndDontSave;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(r - x - .5f, x + .5f - (n - r), 0), dy = Mathf.Max(r - y - .5f, y + .5f - (n - r), 0);
                t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + .5f)));
            }
            t.Apply();
            var s = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(17, 17, 17, 17)); s.hideFlags = HideFlags.HideAndDontSave; return s;
        }
    }

    // The game's own forklift colors, read from whichever player model is loaded.
    static class Palette
    {
        static Color[] _c;
        static float _next;

        static Color[] All()
        {
            if (_c != null || Time.unscaledTime < _next) return _c;
            _next = Time.unscaledTime + 1f;
            var m = Resources.FindObjectsOfTypeAll<PlayerColorManager>().FirstOrDefault(x => x.playerColors != null && x.playerColors.Count > 0);
            if (m == null) return null;
            var f = typeof(ColorChoice).GetFields(AccessTools.all).FirstOrDefault(x => x.FieldType == typeof(Color));
            if (f == null) { Plugin.Log.LogWarning("ColorChoice has no color field: " + string.Join(", ", typeof(ColorChoice).GetFields(AccessTools.all).Select(x => x.FieldType.Name + " " + x.Name).ToArray())); return null; }
            _c = (m.playerUIColors != null && m.playerUIColors.Count == m.playerColors.Count ? m.playerUIColors : m.playerColors).Select(x => { var c = (Color)f.GetValue(x); c.a = 1; return c; }).ToArray();
            return _c;
        }

        public static int Count { get { var a = All(); return a == null ? 0 : a.Length; } }
        public static Color At(int i) { var a = All(); return a == null || i < 0 || i >= a.Length ? new Color(.6f, .35f, .85f) : a[i]; }
        public static int P1Index { get { try { if (SaveManager.isInitialized) return (int)SaveManager.data.GetColorIndex(); } catch (Exception) { } return -1; } }
        public static Color P1()
        {
            int i = P1Index; if (i >= 0) return At(i);
            return new Color(1f, .75f, .15f);
        }
    }

    // The game scales orders, pay and hazards by the number of connected computers.
    // Count the extra players as well, and redo the upcoming shift's setup when that number changes.
    static class Difficulty
    {
        static int _prepared = -1;

        public static void Apply()
        {
            Plugin.Harmony.Patch(AccessTools.Method(typeof(ShiftManager), "ServerPrepareShift"), new HarmonyMethod(typeof(Difficulty), "BeforePrepare"));
            Plugin.Harmony.Patch(AccessTools.PropertyGetter(typeof(PlayersManager), "playerCount"), null, new HarmonyMethod(typeof(Difficulty), "Count"));
        }

        static int Players() { return Mathf.Min(4, Mirror.NetworkServer.connections.Count + Crew.Guests.Count(g => g.Alive || g.Wanted)); }

        static void BeforePrepare(ShiftManager __instance)
        {
            // Online games count their own players.
            if (!Session.Active) { _prepared = -1; return; }
            _prepared = Players();
            AccessTools.Field(typeof(ShiftManager), "_serverPlayerCount").SetValue(__instance, _prepared);
            var w = UnityEngine.Object.FindObjectOfType<WarehouseManager>();
            if (w != null) AccessTools.Field(typeof(WarehouseManager), "_serverPlayerCount").SetValue(w, _prepared);
            Plugin.Log.LogInfo("Shift prepared for " + _prepared + " player(s)");
        }

        static void Count(ref int __result) { __result += Crew.AliveCount; }

        // Called when someone joins or leaves. A shift that is already running keeps its difficulty.
        public static void Changed()
        {
            var s = UnityEngine.Object.FindObjectOfType<ShiftManager>();
            if (s == null || !Session.Active || !Mirror.NetworkServer.active || Players() == _prepared) return;
            if (s.GetShiftPhase().ToString() != "BreakRoom" || s.isTransitioning) return;
            AccessTools.Method(typeof(ShiftManager), "ServerPrepareShift").Invoke(s, null);
        }
    }
}
