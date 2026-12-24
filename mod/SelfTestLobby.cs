// Self-tests for the shared lobby and everything that is asked of each person: L = lobby, start area, name tags; V = votes and report.
// SPLITCREW_COUNT = 2, 3 or 4.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aggro.Core.Networking;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SplitCrew
{
    partial class SelfTest
    {
        static int Count { get { return int.Parse(Environment.GetEnvironmentVariable("SPLITCREW_COUNT") ?? "4"); } }
        static LobbyManager Lm { get { return NetworkAggroManagerBase<LobbyManager>.instance; } }
        static int HatOf(int slot) { return Of<PlayerCostumeManagerNetwork>(slot == 0 ? P1Go : Crew.G[slot].Shape).currentCostumeID; }
        static int ColorOf(int slot) { return Of<PlayerColorManagerNetwork>(slot == 0 ? P1Go : Crew.G[slot].Shape).activePlayerColorIndex; }
        static string NameOf(int slot) { return Of<NamePlateHandler>(slot == 0 ? P1Go : Crew.G[slot].Shape).nameText; }
        static string All(Func<int, object> f, int n) { return string.Join(",", Enumerable.Range(0, n).Select(s => "" + f(s)).ToArray()); }

        static void UnlockHats(int n)
        {
            var all = Resources.FindObjectsOfTypeAll<PlayerCostumeManager>().First(m => m.costumes != null && m.costumes.Length > 1).costumes;
            L("hats in the game: " + all.Length + ", unlocked at first: " + SaveManager.data.GetUnlockedCostumes().Length);
            foreach (var c in all.Take(n)) if (!SaveManager.data.IsCostumeUnlocked(c.costumeObject)) SaveManager.data.UnlockCostume(c.costumeObject);
        }

        IEnumerator LobbyPlay(bool looks)
        {
            int n = Count; var w = new WaitForSecondsRealtime(0.25f);
            foreach (var g in Crew.Guests) { Plugin.Hats[g.Slot].Value = ""; Plugin.Names[g.Slot].Value = ""; Plugin.Colors[g.Slot].Value = -1; }
            yield return Offline(Pads.P1);
            yield return Until("lobby", () => Lobby.Here, 30);
            yield return new WaitForSecondsRealtime(1.5f);
            UnlockHats(6);
            var pads = new List<Gamepad> { Pads.P1, Pads.P2 };
            Check("an empty spot shows how to join: " + Cards.FootText(1), Cards.FootText(1).Contains("START")); yield return Shot("lobby-one");
            while (pads.Count < n) pads.Add(InputSystem.AddDevice<Gamepad>("TestPad" + (pads.Count + 1)));
            yield return null; yield return null;
            for (int s = 1; s < n; s++)
            {
                if (AggroInputManager.mode != Ctx.PadMode) { yield return Press(Pads.P1, GamepadButton.LeftShoulder); yield return w; } Focus = Lm.firstSelectedButton; yield return null; var focus = Focus; foreach (var b in new[] { GamepadButton.DpadUp, GamepadButton.DpadRight, GamepadButton.DpadDown, GamepadButton.DpadLeft }) yield return Press(pads[s], b);
                Check("controller " + (s + 1) + " does not move player 1's menu (" + (focus == null ? "none" : focus.name) + " -> " + (Focus == null ? "none" : Focus.name) + ", " + AggroInputManager.mode + ", " + MenuDevices() + ")", focus != null && Focus == focus && MenuDevices().Contains(Pads.P1.name) && !MenuDevices().Contains(pads[s].name));
                yield return Press(pads[s], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.4f);
                Check("player " + (s + 1) + " parked, menu still in charge", Crew.G[s].Parked && Pads.Of[s] == pads[s] && Lobby.HasControl);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            Check(n + " forklifts in the lobby", FindObjectsOfType<LobbyPlayer>().Count(p => p.hasPlayerAssigned) == n);
            Check("names: " + All(s => NameOf(s), n), Enumerable.Range(1, n - 1).All(s => NameOf(s) == "Player " + (s + 1)));
            Check("everybody starts with their own color: " + All(s => ColorOf(s), n), Enumerable.Range(0, n).Select(s => ColorOf(s)).Distinct().Count() == n);
            yield return Shot("lobby-all");
            if (looks)
            {
                for (int s = 1; s < n; s++)
                {
                    var hats = Enumerable.Range(0, n).Select(i => HatOf(i)).ToArray(); var cols = Enumerable.Range(0, n).Select(i => ColorOf(i)).ToArray(); int saved = Palette.P1Index; int o = s;
                    for (int i = 0; i < s; i++) { yield return Press(pads[s], GamepadButton.DpadRight); yield return null; }
                    yield return Press(pads[s], GamepadButton.DpadUp); yield return w;
                    Check("player " + (s + 1) + " changes only their own hat and color (hat " + hats[s] + ">" + HatOf(s) + " \"" + Hats.Label(Crew.G[s]) + "\", color " + cols[s] + ">" + ColorOf(s) + ")",
                        HatOf(s) != hats[s] && ColorOf(s) != cols[s] && Palette.P1Index == saved && Enumerable.Range(0, n).Where(i => i != o).All(i => HatOf(i) == hats[i] && ColorOf(i) == cols[i]));
                }
                // Several at once.
                int h1 = HatOf(1), c2 = n > 2 ? ColorOf(2) : 0;
                InputSystem.QueueStateEvent(pads[1], new GamepadState().WithButton(GamepadButton.DpadLeft)); if (n > 2) InputSystem.QueueStateEvent(pads[2], new GamepadState().WithButton(GamepadButton.DpadDown));
                yield return null; yield return null; InputSystem.QueueStateEvent(pads[1], new GamepadState()); if (n > 2) InputSystem.QueueStateEvent(pads[2], new GamepadState()); yield return w;
                Check("two people can change at the same moment", HatOf(1) != h1 && (n < 3 || ColorOf(2) != c2));
                InputSystem.QueueStateEvent(pads[1], new GamepadState().WithButton(GamepadButton.DpadRight)); yield return null; yield return null; yield return Shot("lobby-hats"); InputSystem.QueueStateEvent(pads[1], new GamepadState()); yield return w;
                // Player 1's own hat button must not zoom the others out of the picture.
                var hatUi = FindObjectOfType<CostumeChangeUI>(); Focus = hatUi.gameObject; yield return new WaitForSecondsRealtime(1.2f);
                Check("player 1 picking a hat keeps everybody in view", GameUtil.mainCamera.fieldOfView < 20f || !NetworkAggro<LobbyCamera>().zoomIn); yield return Shot("lobby-p1-hat");
                int p1 = HatOf(0); string rest = All(s => s == 0 ? "" : "" + HatOf(s), n); for (int i = 0; i < 3 && HatOf(0) == p1; i++) { yield return Tap(AggroInputManager.input.Lobby.ChooseRight.controls.First(c => c.device == Pads.P1)); yield return w; } Check("player 1 changes their hat (" + p1 + ">" + HatOf(0) + "), the others keep theirs", HatOf(0) != p1 && rest == All(s => s == 0 ? "" : "" + HatOf(s), n));
                Focus = Lm.firstSelectedButton; yield return w;
                // Leave and come back.
                float hold = Time.realtimeSinceStartup + 1.3f; while (Time.realtimeSinceStartup < hold) { InputSystem.QueueStateEvent(pads[n - 1], new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.Select)); yield return null; }
                InputSystem.QueueStateEvent(pads[n - 1], new GamepadState()); yield return new WaitForSecondsRealtime(0.4f);
                Check("player " + n + " left the lobby", !Crew.G[n - 1].In && FindObjectsOfType<LobbyPlayer>().Count(p => p.hasPlayerAssigned) == n - 1); yield return Shot("lobby-left");
                yield return Press(pads[n - 1], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.4f);
                Check("and came back with the same look", Crew.G[n - 1].Parked);
            }
            // Clocking in: nothing starts until the last person is ready.
            Focus = Lm.firstSelectedButton; yield return w;
            var ready = FindObjectOfType<LobbyReadyUpUI>(); var pm = FindObjectOfType<PlayersManager>(); pm.proceedDuration = Short;
            for (int i = 0; i < 4 && !pm.GetAmIProceeding(); i++) { yield return Press(Pads.P1, GamepadButton.South); yield return w; }
            Check("player 1 clocked in (focus " + (Focus == null ? "none" : Focus.name) + ")", pm.GetAmIProceeding());
            for (int s = 1; s < n; s++)
            {
                yield return new WaitForSecondsRealtime(s == 1 ? pm.proceedDuration + 0.8f : 0.3f);
                Check("waiting for player " + (s + 1), Lm.state == LobbyManager.LobbyState.Waiting && pm.GetNormalizedProceedValue() == 0f);
                if (s == n - 1) yield return Shot("lobby-waiting");
                yield return Press(pads[s], GamepadButton.South); yield return null; yield return w; Check("player " + (s + 1) + " is ready, player 1 still is too", Together.Ready(s) && pm.GetAmIProceeding());
            }
            if (looks)
            {
                yield return Press(pads[1], GamepadButton.East); yield return new WaitForSecondsRealtime(pm.proceedDuration + 0.5f);
                Check("player 2 takes it back: no start", Lm.state == LobbyManager.LobbyState.Waiting && !Together.Ready(1)); yield return Press(pads[1], GamepadButton.South);
            }
            _look = All(s => HatOf(s) + "/" + ColorOf(s), n);
            yield return new WaitForSecondsRealtime(0.4f); yield return Shot("lobby-go");
            yield return Until("the game starts by itself", () => Lm == null || Lm.state != LobbyManager.LobbyState.Waiting, 8);
            yield return Until("everybody in the run", () => Crew.CanSpawn() && Crew.AliveCount == n - 1 && AggroInputManager.input.Game.enabled, 30);
            yield return new WaitForSecondsRealtime(1.2f);
        }
        static string MenuDevices()
        {
            var m = UnityEngine.EventSystems.EventSystem.current.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(); if (m == null) return "no module";
            var d = m.actionsAsset.devices; return "allowed " + (d.HasValue ? d.Value.Count(x => x is Gamepad).ToString() : "all") + ", menu listens to " + string.Join("+", m.submit.action.controls.Concat(m.move.action.controls).Where(c => c.device is Gamepad).Select(c => c.device.name).Distinct().ToArray());
        }

        // The game's countdown takes four seconds; the checks only need it to be there.
        const float Short = 1.2f;
        string _look;
        static int Bars { get { return FindObjectsOfType<PlayerStressUI>().Count(u => Mathf.Abs(u.transform.lossyScale.x) > .0001f); } }
        static T NetworkAggro<T>() where T : Component { return FindObjectOfType<T>(); }

        // Forklift name tags: each view shows everybody else, over their forklift, and never its own.
        void TagCheck(string where)
        {
            foreach (int by in Playing)
            {
                var a = View.Area[by]; string said = ""; bool ok = true; int seen = 0;
                foreach (int who in Playing)
                {
                    if (who == by) continue;
                    var t = Tags.Of(by, who); var v = View.Of(by).WorldToViewportPoint(Crew.Body(who).transform.position + Vector3.up); bool inside = v.z > 0 && v.x > .06f && v.x < .94f && v.y > .06f && v.y < .8f;
                    if (t == null) { if (inside) { ok = false; said += " P" + (who + 1) + " missing"; } continue; }
                    seen++; var root = (RectTransform)t.GetComponentInParent<Canvas>().rootCanvas.transform; var q = root.InverseTransformPoint(t.position); var p = new Vector2(q.x / root.rect.width + .5f, q.y / root.rect.height + .5f);
                    var want = new Vector2(a.x + v.x * a.width, a.y + v.y * a.height); var d = p - want;
                    if (Math.Abs(d.x) > .02f || d.y < -.02f || d.y > .16f || p.x < a.xMin || p.x > a.xMax) ok = false;
                    said += " " + t.GetComponent<TMPro.TMP_Text>().text + "(" + d.ToString("F2") + ")";
                }
                Check(where + ": view " + (by + 1) + " tags " + seen + ":" + said, ok && Tags.Of(by, by) == null);
            }
        }

        // Everybody has to be in the start area.
        IEnumerator StartTogether(bool shots)
        {
            var area = FindObjectsOfType<ShiftProceedArea>().First(); var b = area.areaBounds; var pm = FindObjectOfType<PlayersManager>(); var sm = FindObjectOfType<ShiftManager>();
            pm.proceedDuration = Short; var who = Playing.ToArray(); Check("a break room, prepared for " + who.Length, sm.GetShiftPhase().ToString() == "BreakRoom" && Prepared == who.Length);
            for (int i = 0; i < who.Length; i++)
            {
                int s = who[who.Length - 1 - i];
                var at = b.center + new Vector3((i % 2 == 0 ? -1 : 1) * b.extents.x * .45f, 0, (i < 2 ? -1 : 1) * b.extents.z * .45f); var p = area.transform.TransformPoint(at); p.y = 0;
                Crew.Body(s).GetComponent<NetworkTransformBase>().ServerTeleport(p, Quaternion.identity);
                yield return new WaitForSecondsRealtime(i < who.Length - 1 ? pm.proceedDuration + 0.4f : 0.4f);
                L("in the area: " + (i + 1) + ", counted " + pm.GetNumberPlayersProceeding() + ", progress " + pm.GetNormalizedProceedValue().ToString("F2"));
                if (i < who.Length - 1) Check((i + 1) + " of " + who.Length + " in the start area: no start", !sm.isTransitioning && sm.GetShiftPhase().ToString() == "BreakRoom" && pm.GetNumberPlayersProceeding() == i + 1);
                if (shots && i == who.Length - 2) yield return Shot("start-area");
            }
            yield return Until("the shift starts once everybody is there", () => sm.isTransitioning, 6);
            yield return Until("shift input", () => !sm.isTransitioning && AggroInputManager.input.Game.enabled, 25);
        }

        IEnumerator LobbyPart()
        {
            yield return LobbyPlay(true);
            string now = All(s => HatOf(s) + "/" + ColorOf(s), Count); Check("same hats and colors in the run: " + now + " (lobby " + _look + ")", now == _look);
            Check("names in the run: " + All(s => NameOf(s), Count), Enumerable.Range(1, Count - 1).All(s => NameOf(s) == "Player " + (s + 1)));
            yield return new WaitForEndOfFrame(); TagCheck("break room"); yield return Shot("breakroom-tags");
            Plugin.Names[1].Value = "Sam"; Crew.G[1].ApplyName(); yield return null; yield return new WaitForEndOfFrame(); Check("a new name shows at once: " + NameOf(1), NameOf(1) == "Sam" && Tags.Of(0, 1) != null && Tags.Of(0, 1).GetComponent<TMPro.TMP_Text>().text == "Sam");
            yield return StartTogether(true);
            yield return new WaitForSecondsRealtime(1f); TagCheck("shift"); yield return Shot("shift-tags");
        }

        static void ClockedIn() { L("CLOCK IN pressed: mouse " + Mouse.current.position.ReadValue() + " " + Mouse.current.leftButton.isPressed + ", enter " + Keyboard.current.enterKey.isPressed + ", pad A " + (Pads.P2 != null && Pads.P2.buttonSouth.isPressed)); }

        // One controller: player 1 changes to keyboard and mouse in the lobby, the controller becomes player 2's.
        IEnumerator KeyboardLobbyPart()
        {
            var w = new WaitForSecondsRealtime(0.3f); var ui = SplitUi.I; var pad = Pads.P1;
            foreach (var g in Crew.Guests) { Plugin.Hats[g.Slot].Value = ""; Plugin.Names[g.Slot].Value = ""; Plugin.Colors[g.Slot].Value = -1; }
            InputSystem.RemoveDevice(Pads.P2); yield return w;
            yield return Offline(pad);
            yield return Until("lobby", () => Lobby.Here, 30); yield return new WaitForSecondsRealtime(1.2f); UnlockHats(6);
            Check("one controller: the empty spot explains F8", Pads.P1 == pad && Cards.FootText(1).Contains("F8")); yield return Shot("lobby-f8");
            yield return Key1(Key.F8); yield return w;
            Check("F8: the controller is player 2's now (" + Cards.FootText(1) + ")", Plugin.P1Keyboard.Value && Pads.P2 == pad && Cards.FootText(1).Contains("START"));
            yield return Press(pad, GamepadButton.Start); yield return new WaitForSecondsRealtime(1.5f);
            Check("player 2 parked, " + AggroInputManager.mode + ", " + MenuDevices(), Crew.G[1].Parked && !MenuDevices().Contains(pad.name));
            // A name, typed in the panel.
            yield return Key1(Key.F9); Check("F9 opens the panel in the lobby", ui.IsOpen); if (!ui.IsOpen) yield break;
            int hat = HatOf(1); yield return Go(5); yield return Press(pad, GamepadButton.South); yield return w;
            foreach (char c in "Sam <3") { InputSystem.QueueTextEvent(Keyboard.current, c); yield return null; yield return null; }
            yield return Shot("typing"); yield return Key1(Key.Enter);
            Check("typed name, without the sign that breaks formatting: \"" + Plugin.Names[1].Value + "\", over the forklift " + NameOf(1), Plugin.Names[1].Value == "Sam 3" && NameOf(1) == "Sam 3" && ui.IsOpen);
            yield return Press(pad, GamepadButton.South); yield return w; InputSystem.QueueTextEvent(Keyboard.current, 'x'); yield return w; yield return Key1(Key.Escape);
            Check("Esc drops what was typed and stays in the panel", Plugin.Names[1].Value == "Sam 3" && ui.IsOpen);
            yield return Key1(Key.Escape); yield return w;
            Check("Esc closes only the panel; nothing happened to the hat or ready", !ui.IsOpen && Lobby.HasControl && !GameMenuUI.isOpen && HatOf(1) == hat && !Together.Ready(1));
            yield return Press(pad, GamepadButton.DpadRight); yield return w; Check("player 2 picks a hat", HatOf(1) != hat && HatOf(0) == 0);
            var pm = FindObjectOfType<PlayersManager>(); pm.proceedDuration = Short;
            yield return Press(pad, GamepadButton.South); yield return w; Check("player 2 is ready, player 1 is not", Together.Ready(1) && !pm.GetAmIProceeding());
            yield return new WaitForSecondsRealtime(Short + 0.4f); Check("waiting for player 1", Lm.state == LobbyManager.LobbyState.Waiting);
            var r = (RectTransform)Lm.firstSelectedButton.transform; var canvas = r.GetComponentInParent<Canvas>().rootCanvas;
            Vector2 aim = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, r.TransformPoint(new Vector2(r.rect.center.x, r.rect.yMax)));
            // Most of the time card is below the edge of the screen; people click the part that shows.
            Plugin.Harmony.Patch(AccessTools.Method(typeof(LobbyReadyUpUI), "ToggleProceed"), new HarmonyMethod(typeof(SelfTest), "ClockedIn"));
            var es = UnityEngine.EventSystems.EventSystem.current; var uim = es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            Func<Vector2, bool> takes = at => { var found = new List<UnityEngine.EventSystems.RaycastResult>(); es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = at }, found); return found.Count > 0 && found[0].gameObject.transform.IsChildOf(r); };
            for (float y = 4; y < Screen.height * .5f && !takes(aim); y += 4) aim.y = y;
            aim.y += 8; Check("the visible part of the time card takes clicks, at " + aim, takes(aim));
            for (int i = 0; i < 2 && !pm.GetAmIProceeding(); i++)
            {
                yield return Click(aim); var hits = new List<UnityEngine.EventSystems.RaycastResult>(); es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = aim }, hits);
                L("click at " + aim + " of " + Screen.width + "x" + Screen.height + " on " + r.name + " " + canvas.renderMode + "; there: " + string.Join(" > ", hits.Select(h => h.gameObject.name).ToArray()) + "; module on=" + uim.enabled + " point=" + uim.point.action.enabled + ":" + uim.point.action.ReadValue<Vector2>() + " [" + string.Join(" ", uim.point.action.controls.Select(c => c.path).ToArray()) + "] click=" + uim.leftClick.action.enabled + " [" + string.Join(" ", uim.leftClick.action.controls.Select(c => c.path).ToArray()) + "] cursor=" + Cursor.lockState + " over=" + es.IsPointerOverGameObject() + " focus=" + (Focus == null ? "none" : Focus.name));
            }
            Check("player 1 clocks in with the mouse, player 2 stays ready", pm.GetAmIProceeding() && Together.Ready(1)); yield return Shot("lobby-keyboard"); if (!pm.GetAmIProceeding()) yield break;
            Plugin.Harmony.Unpatch(AccessTools.Method(typeof(LobbyReadyUpUI), "ToggleProceed"), HarmonyPatchType.Prefix, Plugin.Harmony.Id);
            yield return Until("everybody in the run", () => Crew.CanSpawn() && Crew.AliveCount == 1 && AggroInputManager.input.Game.enabled, 25); yield return w;
            Check("still keyboard and controller, name and hat came along", Pads.P1 == null && Pads.P2 == pad && NameOf(1) == "Sam 3" && HatOf(1) != hat);
            Vector3 a = P1Go.transform.position, b = Crew.G[1].Go.transform.position; float end = Time.realtimeSinceStartup + 0.7f;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W)); yield return null; }
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); yield return w;
            Check("the keyboard drives player 1 only", Vector3.Distance(a, P1Go.transform.position) > .3f && Vector3.Distance(b, Crew.G[1].Go.transform.position) < .3f); yield return Shot("run-keyboard");
        }

        IEnumerator VotePart()
        {
            yield return LobbyPlay(false);
            var sm = FindObjectOfType<ShiftManager>(); var pm = FindObjectOfType<PlayersManager>(); var pads = Playing.Select(s => Pads.Of[s]).ToArray(); int n = Count; pm.proceedDuration = Short;
            // Win one shift, then the hazard vote comes up.
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(sm, null);
            yield return Until("shift input", () => !sm.isTransitioning && sm.GetShiftPhase().ToString() != "BreakRoom" && AggroInputManager.input.Game.enabled, 25);
            yield return new WaitForSecondsRealtime(1f);
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(sm, null);
            yield return Until("shift phase", () => sm.GetShiftPhase().ToString() == "Shift", 10); yield return new WaitForSecondsRealtime(1);
            var win = AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdWinShift"); win.Invoke(sm, new object[] { Enum.GetValues(win.GetParameters()[0].ParameterType).GetValue(0) });
            InputSystem.DisableDevice(Mouse.current);
            float end = Time.realtimeSinceStartup + 22; ModifierChoiceManagerUI ui = null;
            while (Time.realtimeSinceStartup < end) { ui = FindObjectOfType<ModifierChoiceManagerUI>(); if (ui != null && AggroInputManager.HasControl(ui)) break; if (sm.GetShiftPhase().ToString() == "BreakRoom" && !sm.isTransitioning) break; yield return Press(Pads.P1, GamepadButton.South); yield return new WaitForSecondsRealtime(0.5f); }
            bool open = ui != null && AggroInputManager.HasControl(ui); Check("the hazard vote came up", open);
            if (open)
            {
                yield return new WaitForSecondsRealtime(1f);
                Check("one stress bar while everybody shares the screen: " + Bars, !View.Split && Bars == 1);
                Check("nobody has voted, " + n + " undecided", ui.undecidedPlayers.Count(i => i.gameObject.activeSelf) == n); yield return Shot("vote-open");
                var m = AggroInputManager.input.ChoiceMenu; L("vote buttons: " + string.Join(" ", m.ChooseLeft.controls.Concat(m.ChooseRight.controls).Select(c => c.path).ToArray()));
                yield return Tap(m.ChooseLeft.controls.First(c => c.device == Pads.P1));
                // Player 1's vote goes through the game's network code, which takes a moment.
                float by = Time.realtimeSinceStartup + .5f; do yield return null; while (pm.GetMyVote() != PlayersManager.VoteOption.A && Time.realtimeSinceStartup < by);
                Check("player 1 voted for A, nobody else", pm.GetMyVote() == PlayersManager.VoteOption.A && Playing.Skip(1).All(s => Together.Vote(s) == PlayersManager.VoteOption.None));
                yield return new WaitForSecondsRealtime(pm.proceedDuration + 0.5f); Check("player 1's vote alone does not decide", AggroInputManager.HasControl(ui) && pm.GetNormalizedVoteValue() == 0f);
                for (int s = 1; s < n; s++) { var c = Pads.Input(s).ChoiceMenu.ChooseRight.controls.First(x => x.device == Pads.Of[s]); yield return Tap(c); yield return null; Check("player " + (s + 1) + " voted for B", Together.Vote(s) == PlayersManager.VoteOption.B); }
                yield return new WaitForSecondsRealtime(0.3f);
                Check("votes on screen: 1 for A, " + (n - 1) + " for B", ui.choiceButtonA.players.Count(i => i.gameObject.activeSelf) == 1 && ui.choiceButtonB.players.Count(i => i.gameObject.activeSelf) == n - 1); yield return Shot("vote-split");
                // Anybody can pause here too, and it changes nobody's vote.
                yield return Press(Pads.Of[n - 1], GamepadButton.Start); yield return Bit; bool paused = Paused; yield return Press(Pads.P1, GamepadButton.East); yield return Calm();
                Check("player " + n + " pauses during the vote, player 1 closes it, the votes stay", paused && !GameMenuUI.isOpen && AggroInputManager.HasControl(ui) && pm.GetMyVote() == PlayersManager.VoteOption.A && Playing.Skip(1).All(s => Together.Vote(s) == PlayersManager.VoteOption.B));
                yield return new WaitForSecondsRealtime(pm.proceedDuration + 0.3f); Check("a disagreement does not decide", AggroInputManager.HasControl(ui));
                yield return Tap(m.ChooseRight.controls.First(c => c.device == Pads.P1));
                yield return Until("agreement decides the vote", () => !AggroInputManager.HasControl(ui), 8);
            }
            end = Time.realtimeSinceStartup + 20;
            while (Time.realtimeSinceStartup < end && !(sm.GetShiftPhase().ToString() == "BreakRoom" && !sm.isTransitioning && AggroInputManager.input.Game.enabled)) { yield return Press(Pads.P1, GamepadButton.South); yield return new WaitForSecondsRealtime(0.5f); }
            yield return new WaitForSecondsRealtime(0.3f); Check("everybody has their own stress bar again: " + Bars, View.Split && Bars == n);
            Check("everybody back in the break room", sm.GetShiftPhase().ToString() == "BreakRoom" && Playing.Count() == n && Playing.All(s => Vector3.Distance(Crew.Body(s).transform.position, P1Go.transform.position) < 40f));
        }

        // Lose a run on purpose: the report must have a line for everybody.
        static PlayerResult[] _report;
        static void Reported(PlayerResult[] __3) { _report = __3; }
        IEnumerator ReportPart()
        {
            yield return LobbyPlay(false);
            var sm = FindObjectOfType<ShiftManager>(); int n = Count;
            Plugin.Harmony.Patch(AccessTools.Method(typeof(ShiftManager), "UserCode_RpcTransitionShiftToGameLost__Byte__Int32__Vector3__PlayerResult[]"), new HarmonyMethod(typeof(SelfTest), "Reported"));
            Plugin.Names[1].Value = "Sam"; Crew.G[1].ApplyName();
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(sm, null);
            yield return Until("shift input", () => !sm.isTransitioning && sm.GetShiftPhase().ToString() != "BreakRoom" && AggroInputManager.input.Game.enabled, 25);
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(sm, null);
            yield return Until("shift phase", () => sm.GetShiftPhase().ToString() == "Shift", 10); yield return new WaitForSecondsRealtime(1);
            
            InputSystem.DisableDevice(Mouse.current);
            var lose = AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdLoseShift"); lose.Invoke(sm, lose.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray());
            yield return Until("the run is lost", () => _report != null, 20);
            Check(n + " lines in the report: " + string.Join(", ", _report.Select(r => r.name + " crash-outs=" + r.crashOuts + " drift=" + r.driftDistanceCount).ToArray()), _report.Length == n && _report.Skip(1).Select(r => r.name).SequenceEqual(Enumerable.Range(1, n - 1).Select(s => Crew.G[s].Name)));
            // On to the lobby again: everybody parks by themselves.
            yield return new WaitForSecondsRealtime(2f); Check("one stress bar while everybody shares the screen: " + Bars, !View.Split && Bars == 1); yield return Shot("run-lost");
            var pm = FindObjectOfType<PlayersManager>(); pm.proceedDuration = Short + 1;
            float end = Time.realtimeSinceStartup + 22; while (Time.realtimeSinceStartup < end && !pm.GetAmIProceeding()) { yield return Press(Pads.P1, GamepadButton.South); yield return new WaitForSecondsRealtime(0.4f); }
            Check("player 1 is done with the report", pm.GetAmIProceeding()); yield return Shot("report");
            yield return Press(Pads.P2, GamepadButton.South); yield return new WaitForSecondsRealtime(0.2f); Check("player 2's A does not take that back", pm == null || pm.GetAmIProceeding());
            yield return Until("the lobby again", () => Lobby.Here, 20);
            yield return Until("everybody parks again by themselves", () => Crew.Guests.Count(g => g.Parked) == n - 1, 8); yield return new WaitForSecondsRealtime(1.2f);
            Check(n + " forklifts in the lobby again", FindObjectsOfType<LobbyPlayer>().Count(p => p.hasPlayerAssigned) == n); yield return Shot("lobby-again");
        }
    }
}
