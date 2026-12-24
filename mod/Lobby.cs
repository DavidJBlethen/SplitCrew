// The parts of the online game that treat everybody as a person of their own, for the extra players too:
// parking in the lobby with a hat and color, being ready, voting, the final report and name tags.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Aggro.Core;
using Aggro.Core.Networking;
using HarmonyLib;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SplitCrew
{
    // The lobby has four parked forklifts waiting for four connections. An extra player simply takes the next one.
    static class Lobby
    {
        static readonly FieldInfo SpotsF = AccessTools.Field(typeof(LobbyManager), "_serverAvailablePlayers");
        static LobbyManager _lm;
        static float _since;

        // A splitscreen game is in the lobby and player 1 has parked.
        public static bool Here { get; private set; }
        public static bool Open { get { return Here && !Pause.Leaving && _lm != null && _lm.state == LobbyManager.LobbyState.Waiting; } }
        public static LobbyManager Manager { get { return _lm; } }
        public static bool HasControl { get { return Open && AggroInputManager.HasControl(_lm); } }

        public static void Apply()
        {
            // Changing a hat zooms in on one forklift. Not while others are standing next to it.
            Plugin.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LobbyCamera), "OnUpdatePresentation"), new HarmonyMethod(typeof(Lobby), "StayWide"));
        }

        static void StayWide(LobbyCamera __instance) { if (Here && Crew.Guests.Any(g => g.Parked)) __instance.zoomIn = false; }

        public static void Tick()
        {
            bool here = Session.Active && NetworkServer.active && NetworkClient.localPlayer != null && NetworkAggroManagerBase<LobbyManager>.ManagerExists()
                && NetworkClient.localPlayer.GetComponent<LobbyPlayer>() != null;
            if (here && !Here) { _lm = NetworkAggroManagerBase<LobbyManager>.instance; _since = Time.unscaledTime; }
            Here = here;
            if (!here) { Cards.Hide(); return; }
            foreach (var g in Crew.Guests) if (g.Parked) Drive(g);
            Cards.Tick();
        }

        // One after the other, so everybody gets their entrance.
        public static bool MayPark(int slot) { return Open && Time.unscaledTime - _since > .5f + .45f * slot; }

        public static LobbyPlayer Spot(int slot)
        {
            if (_lm == null) return null;
            var all = (List<LobbyPlayer>)SpotsF.GetValue(_lm);
            return all != null && slot < all.Count ? all[slot] : null;
        }

        static void Drive(Guest g)
        {
            var pad = Pads.Of[g.Slot];
            if (pad == null || !HasControl || SplitUi.I.IsOpen || Pause.Near || pad.selectButton.isPressed) return;
            if (!Together.Ready(g.Slot))
            {
                int hat = Step(pad.dpad.right, pad.leftStick.right) - Step(pad.dpad.left, pad.leftStick.left), col = Step(pad.dpad.up, pad.leftStick.up) - Step(pad.dpad.down, pad.leftStick.down);
                if (hat != 0) { Hats.Next(g, hat); Play<CostumeChangeUI>("changeCostumeSFX"); }
                else if (col != 0 && Palette.Count > 1)
                {
                    Plugin.Colors[g.Slot].Value = Crew.NextColor(g.Slot, col);
                    Crew.ApplyColors(); Play<ColorChangeUI>("changeColorSFX");
                }
            }
            if (pad.buttonSouth.wasPressedThisFrame && !Together.Ready(g.Slot))
            {
                if (!_lm.IsCurrentContractUnlocked()) { Play<LobbyReadyUpUI>("failToReadySFX"); return; }
                Together.SetReady(g.Slot, true); Play<LobbyReadyUpUI>("checkReadyUpSFX");
            }
            else if ((pad.buttonEast.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame) && Together.Ready(g.Slot))
            {
                Together.SetReady(g.Slot, false); Play<LobbyReadyUpUI>("uncheckReadyUpSFX");
            }
        }

        static int Step(UnityEngine.InputSystem.Controls.ButtonControl a, UnityEngine.InputSystem.Controls.ButtonControl b) { return a.wasPressedThisFrame || b.wasPressedThisFrame ? 1 : 0; }

        // The lobby's own sounds, from wherever the game keeps them.
        static readonly Dictionary<string, FMODUnity.StudioEventEmitter> _sfx = new Dictionary<string, FMODUnity.StudioEventEmitter>();
        static void Play<T>(string field) where T : Component
        {
            FMODUnity.StudioEventEmitter e;
            if (!_sfx.TryGetValue(field, out e) || e == null)
            {
                var ui = UnityEngine.Object.FindObjectOfType<T>(); if (ui == null) return;
                _sfx[field] = e = Hud.Get(ui, field) as FMODUnity.StudioEventEmitter;
            }
            if (e != null) e.Play();
        }
    }

    // Everybody shares the hats unlocked in the save; who wears which is remembered in the settings file.
    static class Hats
    {
        static readonly MethodInfo Refresh = AccessTools.Method(typeof(PlayerCostumeManager), "SetUpUnlockedIndicies");
        static readonly FieldInfo UnlockedF = AccessTools.Field(typeof(PlayerCostumeManager), "unlockedCostumeIndicies");

        static int[] Unlocked(PlayerCostumeManager m) { Refresh.Invoke(m, null); return (int[])UnlockedF.GetValue(m); }

        static int Current(PlayerCostumeManager m, int[] all, int slot)
        {
            int at = Array.FindIndex(all, i => m.costumes[i].costumeObject.name == Plugin.Hats[slot].Value);
            // Nothing chosen yet, or no longer unlocked: the plain worker.
            return Mathf.Max(0, at >= 0 ? at : Array.IndexOf(all, 0));
        }

        static PlayerCostumeManager Of(GameObject go) { return go == null ? null : go.GetComponentInChildren<PlayerCostumeManager>(true); }

        public static int Count(Guest g) { var m = Of(g.Shape); return m == null ? 0 : Unlocked(m).Length; }

        public static string Label(Guest g)
        {
            var m = Of(g.Shape); if (m == null) return "";
            var all = Unlocked(m); if (all.Length == 0) return "";
            var c = m.costumes[all[Current(m, all, g.Slot)]];
            // The game keeps a code there and looks up the name in the player's language.
            string id = c.costumeObject.costumeName, said = string.IsNullOrEmpty(id) ? null : LocalizedText.GetText(id, false);
            return string.IsNullOrEmpty(said) || said == id ? c.name : said;
        }

        public static void Next(Guest g, int by)
        {
            var m = Of(g.Shape); if (m == null) return;
            var all = Unlocked(m); if (all.Length == 0) return;
            int i = ((Current(m, all, g.Slot) + by) % all.Length + all.Length) % all.Length;
            Plugin.Hats[g.Slot].Value = m.costumes[all[i]].costumeObject.name;
            Wear(g.Shape, g.Slot);
        }

        public static void Wear(GameObject go, int slot)
        {
            var m = Of(go); var net = go == null ? null : go.GetComponentInChildren<PlayerCostumeManagerNetwork>(true); if (m == null || net == null) return;
            var all = Unlocked(m); if (all.Length == 0) return;
            // Not through SetCostumeIndex: that also writes player 1's save.
            var p = AccessTools.Property(typeof(PlayerCostumeManagerNetwork), "NetworkcurrentCostumeID");
            p.SetValue(net, Convert.ChangeType(all[Current(m, all, slot)], p.PropertyType), null);
            m.ResetAllCostumes();
        }
    }

    // Ready checks and votes. The game asks every connection; extra players share one, so they are asked here.
    // It also throws out ready marks and votes of anybody it does not know, which is why these are kept apart.
    static class Together
    {
        static readonly bool[] _ready = new bool[Crew.Max], _asked = new bool[Crew.Max];
        static readonly PlayersManager.VoteOption[] _vote = new PlayersManager.VoteOption[Crew.Max];
        static readonly FieldInfo TimedF = AccessTools.Field(typeof(PlayersManager), "_serverProceedUseTimer"), VoteF = AccessTools.Field(typeof(PlayersManager), "_serverCurrentVote");
        static readonly FieldInfo AskedF = AccessTools.Field(typeof(ShiftProceedArea), "_requested");
        static readonly MethodInfo AreaM = AccessTools.DeclaredMethod(typeof(ShiftProceedArea), "OnUpdateSimulation");
        static bool _again, _voting;

        public static void Apply()
        {
            Pre(typeof(PlayersManager), "RequestProceed", "AskProceed"); Pre(typeof(PlayersManager), "RequestCancel", "AskCancel"); Pre(typeof(PlayersManager), "RequestVote", "AskVote");
            Pre(typeof(PlayersManager), "GetAmIProceeding", "AmReady"); Pre(typeof(PlayersManager), "GetMyVote", "MyVote");
            Post(typeof(PlayersManager), "ServerIsReadyToProceed", "AllReady"); Post(typeof(PlayersManager), "ServerIsReadyToVote", "AllVoted");
            Post(typeof(PlayersManager), "GetNumberPlayersProceeding", "CountReady"); Post(typeof(PlayersManager), "GetAllPlayerVotes", "ListVotes");
            Post(typeof(PlayersManager), "ServerStartProceed", "NobodyReady"); Post(typeof(PlayersManager), "ServerResetProceeding", "NobodyReady");
            Post(typeof(PlayersManager), "ServerStartVote", "NoVotes"); Post(typeof(PlayersManager), "ServerResetVote", "NoVotes");
            Post(typeof(ShiftProceedArea), "OnUpdateSimulation", "Area");
            Post(typeof(ModifierChoiceManagerUI), "OnInputControlGained", "VoteOpens"); Post(typeof(ModifierChoiceManagerUI), "OnInputControlLost", "VoteCloses");
            Pre(typeof(ModifierChoiceManagerUI), "OnUpdatePresentation", "Choose");
            Pre(typeof(ShiftManager), "RpcTransitionShiftToGameWon", "WonResults"); Pre(typeof(ShiftManager), "RpcTransitionShiftToGameLost", "LostResults");
        }

        static void Pre(Type t, string n, string p) { Plugin.Harmony.Patch(CorePatches.Must(t, n), new HarmonyMethod(typeof(Together), p)); }
        static void Post(Type t, string n, string p) { Plugin.Harmony.Patch(CorePatches.Must(t, n), null, new HarmonyMethod(typeof(Together), p)); }

        // Somebody whose controller is gone cannot answer, so nobody waits for them.
        static bool Counts(int s) { return Crew.G[s].In && Pads.Of[s] != null; }
        static IEnumerable<int> Counted { get { for (int s = 1; s < Crew.Max; s++) if (Counts(s)) yield return s; } }

        public static bool Ready(int slot) { return _ready[slot]; }
        public static PlayersManager.VoteOption Vote(int slot) { return _vote[slot]; }
        public static void Forget(int slot) { _ready[slot] = _asked[slot] = false; _vote[slot] = PlayersManager.VoteOption.None; }

        public static void SetReady(int slot, bool on)
        {
            _ready[slot] = on;
            var spot = Crew.G[slot].Spot; var tag = spot == null ? null : spot.GetComponentInChildren<NamePlateHandler>(true);
            if (tag != null) tag.Networkproceeding = on;
        }

        static bool AskProceed() { int s = Ctx.Cur; if (s == 0) return true; _ready[s] = true; return false; }
        static bool AskCancel() { int s = Ctx.Cur; if (s == 0) return true; _ready[s] = false; return false; }
        static bool AskVote(PlayersManager.VoteOption __0) { int s = Ctx.Cur; if (s == 0) return true; if (__0 != PlayersManager.VoteOption.None) _vote[s] = __0; return false; }
        static bool AmReady(ref bool __result) { int s = Ctx.Cur; if (s == 0) return true; __result = _ready[s]; return false; }
        static bool MyVote(ref PlayersManager.VoteOption __result) { int s = Ctx.Cur; if (s == 0) return true; __result = _vote[s]; return false; }

        // The same check is used to wait for computers to finish loading or fading. Only in the lobby and
        // the break room is it about people, and only there may an extra player hold things up.
        static bool AboutPeople(PlayersManager pm)
        {
            if (!Session.Active || !(bool)TimedF.GetValue(pm)) return false;
            if (Lobby.Here) return Lobby.Open;
            if (!NetworkAggroManagerBase<ShiftManager>.ManagerExists()) return false;
            var s = NetworkAggroManagerBase<ShiftManager>.instance;
            return !s.isTransitioning && s.GetShiftPhase().ToString() == "BreakRoom";
        }

        static void AllReady(PlayersManager __instance, ref bool __result) { if (__result && AboutPeople(__instance) && Counted.Any(s => !_ready[s])) __result = false; }
        static void AllVoted(PlayersManager __instance, ref bool __result)
        {
            if (!__result || !Session.Active) return;
            var want = (PlayersManager.VoteOption)VoteF.GetValue(__instance);
            if (Counted.Any(s => _vote[s] != want)) __result = false;
        }
        static void CountReady(ref int __result) { __result += Counted.Count(s => _ready[s]); }
        static void ListVotes(List<PlayersManager.PlayerVote> __0)
        {
            foreach (var g in Crew.Guests) if (g.Alive && __0.Count < 4) __0.Add(new PlayersManager.PlayerVote { player = g.Entity, vote = _vote[g.Slot] });
        }
        static void NobodyReady() { for (int s = 1; s < Crew.Max; s++) SetReady(s, false); }
        static void NoVotes() { for (int s = 1; s < Crew.Max; s++) _vote[s] = PlayersManager.VoteOption.None; }

        // The start area checks one player per computer; run the same check for each extra player.
        static void Area(ShiftProceedArea __instance)
        {
            if (_again) return;
            foreach (var g in Crew.Guests)
            {
                if (!g.Alive) continue;
                var p1 = AskedF.GetValue(__instance);
                _again = true; Ctx.Push(g.Slot); AskedF.SetValue(__instance, _asked[g.Slot]);
                try { AreaM.Invoke(__instance, null); _asked[g.Slot] = (bool)AskedF.GetValue(__instance); }
                finally { AskedF.SetValue(__instance, p1); Ctx.Pop(); _again = false; }
            }
        }

        static void VoteOpens() { _voting = true; }
        static void VoteCloses() { _voting = false; for (int s = 1; s < Crew.Max; s++) { var i = Pads.Input(s); if (i != null) i.ChoiceMenu.Disable(); } }

        static void Choose(ModifierChoiceManagerUI __instance)
        {
            if (!_voting) return;
            foreach (int s in Counted)
            {
                var m = Pads.Input(s).ChoiceMenu; if (!m.enabled) { m.Enable(); continue; }
                var to = m.ChooseLeft.WasPressedThisFrame() ? __instance.choiceButtonA : m.ChooseRight.WasPressedThisFrame() ? __instance.choiceButtonB : null;
                if (to == null) continue;
                _vote[s] = to.voteOption; AudioManager.PlaySfx(__instance.voteSfx);
            }
        }

        static void WonResults(ref PlayerResult[] __5) { AddResults(ref __5); }
        static void LostResults(ref PlayerResult[] __3) { AddResults(ref __3); }

        // The report has room for four. Every computer sends one line; the extra players' lines are added here.
        static void AddResults(ref PlayerResult[] all)
        {
            var l = all.ToList();
            foreach (var g in Crew.Guests)
            {
                if (!g.Alive || l.Count >= 4) continue;
                l.Add(new PlayerResult
                {
                    color = g.Go.GetComponentInChildren<PlayerColorManager>(true).GetPlayerColor(true),
                    crashOuts = (short)g.Go.GetComponentInChildren<PlayerStress>(true).crashOutCount,
                    nitroCount = (short)g.Go.GetComponentInChildren<NitroController>(true).nitroUseCount,
                    upgradeCount = (byte)g.Go.GetComponentInChildren<PlayerUpgrades>(true).upgradeCount,
                    driftDistanceCount = Mathf.CeilToInt(g.Go.GetComponentInChildren<VehicleController>(true).distanceDrifted),
                    name = g.Name
                });
            }
            all = l.ToArray();
        }
    }

    // Name tags during a run. The game hides the local player's own and places the others for one camera;
    // here every view shows everybody except the player it belongs to.
    static class Tags
    {
        class Tag { public int By, Who; public GameObject Go; public NamePlateHandler Src; public RectTransform Box; public TextMeshProUGUI Text; public Transform At; public float Lift; public Vector3 Size; public PlayerColorManager Colors; public PlayerEffects Fx; }
        static readonly Tag[,] _all = new Tag[Crew.Max, Crew.Max];
        static readonly FieldInfo PlateF = AccessTools.Field(typeof(NamePlateHandler), "namePlate");
        static Transform _attic;

        public static void Tick()
        {
            bool on = View.Split && View.Slots.Count > 1 && Plugin.NameTags.Value && !Dark();
            for (int by = 0; by < Crew.Max; by++) for (int who = 0; who < Crew.Max; who++)
            {
                if (by == who) continue;
                var t = _all[by, who];
                var body = View.Slots.Contains(by) && View.Slots.Contains(who) ? Crew.Body(who) : null;
                if (t != null && (body == null || t.Go == null || t.Src == null || t.Src.gameObject != body)) { if (t.Go != null) UnityEngine.Object.Destroy(t.Go); t = _all[by, who] = null; }
                if (body == null) continue;
                if (t == null) { if (!on) continue; t = _all[by, who] = Make(by, who, body); if (t == null) continue; }
                var cam = View.Aim(by); var p = t.At.position + Vector3.up * t.Lift;
                var v = !on || cam == null ? Vector3.back : cam.WorldToViewportPoint(p);
                bool show = v.z > 0 && v.x > .01f && v.x < .99f && v.y > .01f && v.y < .97f && !(t.Fx != null && t.Fx.syncInvisible);
                if (t.Go.activeSelf != show) t.Go.SetActive(show);
                if (!show) continue;
                Vector2 at; var a = View.Area[by];
                // The interface camera covers the whole screen, whatever size the game draws the world at.
                var ui = GameUtil.uiCamera; var on2 = ui.ViewportToScreenPoint(new Vector3(a.x + v.x * a.width, a.y + v.y * a.height, 1));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(t.Box, on2, ui, out at);
                t.Text.transform.localPosition = at; t.Text.transform.localScale = t.Size * View.Zoom(by);
                if (t.Text.text != t.Src.nameText) t.Text.text = t.Src.nameText;
                var c = t.Colors.GetPlayerColor(true); if (t.Text.color != c) t.Text.color = c;
            }
        }

        // The power cut hides names online as well.
        static bool Dark()
        {
            ModifierFaultyWiring w;
            return NetworkAggroManagerBase<ModifierManager>.ManagerExists() && NetworkAggroManagerBase<ModifierManager>.instance.TryGetModiferAs<ModifierFaultyWiring>(out w) && w.lightsOffValue >= .8f;
        }

        static Tag Make(int by, int who, GameObject body)
        {
            var src = body.GetComponentInChildren<NamePlateHandler>(true); if (src == null || PlateF.GetValue(src) == null) return null;
            if (_attic == null) { var g = new GameObject("SplitCrew tags"); g.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(g); _attic = g.transform; }
            var go = UnityEngine.Object.Instantiate((GameObject)PlateF.GetValue(src), _attic); go.name = "Name of P" + (who + 1) + " for P" + (by + 1);
            var ui = go.GetComponent<NamePlateUI>();
            var t = new Tag { By = by, Who = who, Go = go, Src = src, Box = ui.container, Text = ui.nameTextUI, Lift = ui.offset, Size = ui.nameTextUI.transform.localScale, Colors = src.playerColorManager, Fx = body.GetComponentInChildren<PlayerEffects>(true) };
            t.At = src.playerUITransform; ui.readyUpParent.SetActive(false); ui.canvas.worldCamera = GameUtil.uiCamera; ui.container.gameObject.SetActive(true);
            // Only the picture is wanted: without its scripts it stays where it is put.
            for (int pass = 0; pass < 3; pass++)
                foreach (var m in go.GetComponentsInChildren<MonoBehaviour>(true).Reverse())
                    if (m != null && !(m is Graphic || m is LayoutGroup || m is LayoutElement || m is ContentSizeFitter || m is CanvasScaler)) UnityEngine.Object.DestroyImmediate(m);
            go.SetActive(false); go.transform.SetParent(null, false); UnityEngine.Object.DontDestroyOnLoad(go);
            return t;
        }

        public static int Showing(int by) { return Enumerable.Range(0, Crew.Max).Count(w => _all[by, w] != null && _all[by, w].Go != null && _all[by, w].Go.activeSelf); }
        public static RectTransform Of(int by, int who) { var t = _all[by, who]; return t == null || t.Go == null || !t.Go.activeSelf ? null : t.Text.rectTransform; }
    }
}
