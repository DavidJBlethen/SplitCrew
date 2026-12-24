// Self-tests for pausing: everybody opens, uses and closes the pause menu. M = in the parking lot, and leaving it for the title; I = in a run.
// J and E = the same two with player 1 on the keyboard. SPLITCREW_COUNT = 2, 3 or 4.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aggro.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace SplitCrew
{
    partial class SelfTest
    {
        static GameMenuUI PauseMenu { get { return AggroManagerBase<GameMenuUI>.instance; } }
        static bool Paused { get { return GameMenuUI.isOpen && AggroInputManager.HasControl(PauseMenu); } }
        static string At { get { return Focus == null ? "nothing" : Focus.name; } }
        static int CardsUp { get { return Enumerable.Range(1, 3).Count(s => Cards.Of(s) != null); } }
        static string Clips { get { return string.Join("+", PauseMenu.GetComponentsInChildren<EnableOnSelectUI>().Where(c => ((GameObject)F(c, "objectToEnable")).activeInHierarchy).Select(c => c.name).ToArray()); } }
        static readonly WaitForSecondsRealtime Bit = new WaitForSecondsRealtime(0.4f);

        // The game lets nobody open the menu again until it has finished closing.
        IEnumerator Calm() { yield return Bit; while ((bool)F(PauseMenu, "_animating")) yield return null; yield return Frames(3); }

        // null = player 1's keyboard.
        IEnumerator PressStart(int s) { if (Pads.Of[s] == null) yield return Key1(Key.Escape); else yield return Press(Pads.Of[s], GamepadButton.Start); }

        // Everybody in turn opens it; the next one moves around in it and closes it.
        IEnumerator PauseRound(string where, Func<bool> back, Func<string> state)
        {
            int n = Count; bool kb = Plugin.P1Keyboard.Value; string before = state();
            for (int s = 0; s < n; s++)
            {
                int other = (s + 1) % n; if (Pads.Of[other] == null) other = 1;
                yield return PressStart(s); yield return Bit; string first = At;
                Check(where + ": player " + (s + 1) + " pauses, " + first + " selected, cards " + CardsUp, Paused && CardsUp == 0 && (Focus != null || Pads.Of[s] == null)); if (s < 2) yield return Shot(where.Replace(' ', '-') + "-paused-by-" + (s + 1));
                yield return Press(Pads.Of[other], GamepadButton.DpadDown); yield return Bit; string one = At; yield return Press(Pads.Of[other], GamepadButton.DpadDown); yield return Bit;
                Check("  player " + (other + 1) + " moves in it: " + first + " > " + one + " > " + At, Focus != null && At != one && At != first); Check("  the paperclip marks only that: " + Clips, Clips == At);
                if (s % 2 == 0) yield return PressStart(other); else yield return Press(Pads.Of[other], GamepadButton.East);
                yield return null; yield return null; Check("  and closes it", !GameMenuUI.isOpen && back()); yield return Calm();
                Check("  it stays closed and nothing else happened: " + state() + ", " + AggroInputManager.mode, !GameMenuUI.isOpen && back() && state() == before && AggroInputManager.mode == (kb ? CorePatches.KeyboardMode : Ctx.PadMode) && !Pads.Shared && Pads.Divided);
            }
            // The one who is not player 1 opens it, player 1 closes it.
            yield return PressStart(1); yield return Bit; yield return PressStart(0); yield return Calm(); Check(where + ": player 1 closes what player 2 opened", !GameMenuUI.isOpen && back());
            // Holding Start keeps it open.
            for (int i = 0; i < 40; i++) { InputSystem.QueueStateEvent(Pads.Of[1], new GamepadState().WithButton(GamepadButton.Start)); yield return null; } Check(where + ": holding Start pauses once", Paused); InputSystem.QueueStateEvent(Pads.Of[1], new GamepadState()); yield return Bit;
            Check("  and it is still there after letting go", Paused);
            // Into the options and back: B closes one thing at a time.
            Focus = (GameObject)F(PauseMenu, "optionButton"); yield return null; yield return Press(Pads.Of[1], GamepadButton.South); yield return Bit; bool options = !Paused && Pause.Up && Pads.Shared;
            yield return Press(Pads.Of[1], GamepadButton.East); yield return Bit; Check(where + ": player 2 goes into the options and back to the menu", options && Paused); yield return Press(Pads.Of[1], GamepadButton.East); yield return Calm();
            Check("  and out of it, nothing else happened: " + state(), !GameMenuUI.isOpen && back() && state() == before);
            // Select + Start is for leaving.
            var pad = Pads.Of[1]; Action<bool, bool> hold = (sel, start) => { var g = new GamepadState(); if (sel) g = g.WithButton(GamepadButton.Select); if (start) g = g.WithButton(GamepadButton.Start); InputSystem.QueueStateEvent(pad, g); };
            hold(true, false); yield return Frames(3); hold(true, true); yield return Bit; bool up = GameMenuUI.isOpen; hold(false, false); yield return Bit; Check(where + ": Select, then Start does not pause", !up && !GameMenuUI.isOpen && Crew.G[1].In);
            hold(false, true); yield return Frames(3); hold(true, true); yield return Bit; up = GameMenuUI.isOpen; hold(false, false); yield return Bit; Check(where + ": Start, then Select neither", !up && !GameMenuUI.isOpen && Crew.G[1].In);
        }

        IEnumerator PausePart(bool kb, bool run)
        {
            int n = Count; Plugin.P1Keyboard.Value = kb; yield return Offline(kb ? null : Pads.P1); yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1f);
            var pads = Gamepad.all.ToList(); while (pads.Count < (kb ? n - 1 : n)) { pads.Add(InputSystem.AddDevice<Gamepad>("TestPad" + (pads.Count + 1))); yield return Frames(2); }
            foreach (var p in pads.Skip(kb ? 0 : 1).Take(n - 1)) { yield return Press(p, GamepadButton.Start); yield return Bit; }
            yield return new WaitForSecondsRealtime(1.2f); Check(n + " players, player 1 on the " + (Plugin.P1Keyboard.Value ? "keyboard" : "controller"), Enumerable.Range(1, n - 1).All(s => Crew.G[s].Parked) && Plugin.P1Keyboard.Value == kb && CardsUp >= n - 1);
            if (!run) { yield return PauseLobby(n, kb); yield break; }
            yield return ToRun(() => Enumerable.Range(1, n - 1).All(s => Crew.G[s].Alive)); yield return Bit; yield return PauseRun(n);
        }

        IEnumerator PauseLobby(int n, bool kb)
        {
            yield return PauseRound("parking lot", () => Lobby.HasControl, () => All(s => HatOf(s) + "/" + ColorOf(s) + "/" + Together.Ready(s), n));
            Focus = Lm.firstSelectedButton; yield return null; string at = At; yield return Press(Pads.Of[1], GamepadButton.DpadDown); yield return Press(Pads.Of[1], GamepadButton.DpadUp); yield return Bit;
            Check("parking lot: player 1's own menu is theirs again: " + MenuDevices(), At == at && MenuDevices().StartsWith("allowed " + (kb ? 0 : 1)));

            yield return LeaveLobby();
        }

        IEnumerator PauseRun(int n)
        {
            yield return PauseRound("break room", () => AggroInputManager.isPlayerInControl && AggroInputManager.input.Game.enabled, () => Playing.Count() + " driving");
            yield return PressStart(n - 1); yield return new WaitForSecondsRealtime(0.8f); Check("the game stands still: " + Time.timeScale, Time.timeScale < .05f);
            // The splitscreen settings from there, and back out again.
            Focus = Entry(); yield return null; yield return Press(Pads.Of[1], GamepadButton.South); yield return Bit; Check("player 2 opens the splitscreen settings from it", SplitUi.I.IsOpen && Pads.Shared); yield return Press(Pads.Of[1], GamepadButton.East); yield return Bit;
            Check("B goes back to the pause menu", !SplitUi.I.IsOpen && Paused); yield return Press(Pads.Of[1], GamepadButton.East); yield return Bit; Check("and B again back to the game: " + Time.timeScale, !GameMenuUI.isOpen && Time.timeScale == 1f);
            for (int s = 1; s < n; s++)
            {
                var from = Crew.Body(s).transform.position; float stray = 0, end = Time.realtimeSinceStartup + 0.6f;
                while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState { leftStick = new Vector2(0, -1) }); yield return null; foreach (int p in Playing) if (p != s) stray = Math.Max(stray, Input(p)); }
                InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState()); yield return Frames(3); Check("controller " + (Pads.Of[s].name) + " drives only player " + (s + 1) + " again", Vector3.Distance(from, Crew.Body(s).transform.position) > .25f && stray == 0f);
            }

        }

        // Back to the title from the parking lot: the cards go at once and never sit on the black screen.
        IEnumerator LeaveLobby()
        {
            yield return Bit; Check("player 2 is parked, cards " + CardsUp, Crew.G[1].Parked && CardsUp > 0);
            yield return Press(Pads.Of[1], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.8f); Check("player 2 paused", Paused);
            var fade = Resources.FindObjectsOfTypeAll<FadeManager>().First(f => f.gameObject.scene.IsValid()); var black = (Image[])F(fade, "fadeImages"); var fadeCanvas = (Canvas)F(fade, "canvas"); var mine = Resources.FindObjectsOfTypeAll<Canvas>().First(c => c.name == "SplitCrew UI");
            Check("everything of ours is drawn under the fade (" + mine.sortingOrder + " < " + fadeCanvas.sortingOrder + ")", mine.sortingOrder < fadeCanvas.sortingOrder);
            PauseMenu.OnQuitToTitle(); int seen = 0, frames = 0; bool again = false, half = false, full = false; float until = Time.realtimeSinceStartup + 12;
            while (FindObjectOfType<Title>() == null && Time.realtimeSinceStartup < until)
            {
                if (frames % 6 == 0) InputSystem.QueueStateEvent(Pads.Of[1] ?? Gamepad.all[0], frames % 12 == 0 ? new GamepadState().WithButton(GamepadButton.Start) : new GamepadState());
                yield return null; frames++; seen += CardsUp; again |= GameMenuUI.isOpen; float a = black.Max(i => i.color.a);
                if (!half && a > .3f && a < .8f) { half = true; yield return Shot("fading"); } if (!full && a > .99f) { full = true; yield return Shot("black"); }
            }
            Check("leaving: no cards during the fade (" + seen + " in " + frames + " frames), no menu from pressing Start", seen == 0 && !again && frames > 5); foreach (var p in Gamepad.all) InputSystem.QueueStateEvent(p, new GamepadState());
            yield return new WaitForSecondsRealtime(1f); Check("at the title, nobody left over", FindObjectOfType<Title>() != null && !Crew.AnyIn && !Session.Active && CardsUp == 0); yield return Shot("title-again");
        }
    }
}
