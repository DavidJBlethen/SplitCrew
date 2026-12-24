// Self-test: H = everybody honks in the parking lot and in the run, each only their own; and the phone, which is only for playing alone. SPLITCREW_COUNT = 2, 3 or 4.
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SplitCrew
{
    partial class SelfTest
    {
        static bool Honking(int s) { var g = s == 0 ? P1Go : Crew.G[s].Shape; return g != null && Of<PingController>(g).Networkbeeping; }
        static string Honkers { get { return string.Join(",", Enumerable.Range(0, Count).Where(s => Honking(s)).Select(s => "P" + (s + 1)).ToArray()); } }
        static void HoldY(Gamepad pad, bool on) { InputSystem.QueueStateEvent(pad, on ? new GamepadState().WithButton(GamepadButton.North) : new GamepadState()); }
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator Horns(string where, Gamepad[] pads)
        {
            for (int s = 0; s < pads.Length; s++)
            {
                HoldY(pads[s], true); yield return Frames(12); string who = Honkers; HoldY(pads[s], false); yield return Frames(8);
                Check(where + ": controller " + (s + 1) + " honks " + who + ", then " + (Honkers == "" ? "quiet" : Honkers), who == "P" + (s + 1) && Honkers == "");
            }
            foreach (var p in pads) HoldY(p, true); yield return Frames(12);
            Check(where + ": all at once " + Honkers, Honkers == string.Join(",", Enumerable.Range(1, pads.Length).Select(s => "P" + s).ToArray())); yield return Shot(where.Replace(' ', '-'));
            foreach (var p in pads) HoldY(p, false); yield return Frames(8); Check(where + ": quiet again", Honkers == "");
        }

        static TipTapPhoneVisual Phone { get { return Aggro.Core.AggroManagerBase<TipTapPhoneVisual>.instance; } }
        IEnumerator Flick(int slot, float y)
        {
            for (int i = 0; i < 6; i++) { InputSystem.QueueStateEvent(Pads.Of[slot], new GamepadState { rightStick = new Vector2(0, y) }); yield return null; }
            InputSystem.QueueStateEvent(Pads.Of[slot], new GamepadState()); yield return Frames(6);
        }

        IEnumerator HornPart()
        {
            int n = Count; yield return Offline(Pads.P1); yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1f);
            for (int s = 1; s < n; s++)
            {
                var pad = s == 1 ? Pads.P2 : InputSystem.AddDevice<Gamepad>("TestPad" + (s + 1)); yield return Frames(2);
                yield return Press(pad, GamepadButton.Start); yield return new WaitForSecondsRealtime(0.4f);
            }
            var pads = Pads.Of.Take(n).ToArray(); yield return new WaitForSecondsRealtime(1.2f);
            yield return Horns("parking lot", pads);
            // The horn does nothing else there, and does not get stuck when somebody leaves in the middle of it.
            var last = Crew.G[n - 1]; int hat = HatOf(n - 1), color = ColorOf(n - 1); bool ready = Together.Ready(n - 1);
            HoldY(pads[n - 1], true); yield return Frames(8); var spot = last.Spot; Check("honking changes nothing else", HatOf(n - 1) == hat && ColorOf(n - 1) == color && Together.Ready(n - 1) == ready && last.Parked);
            last.Leave(); yield return Frames(8); Check("leaving stops the horn", !last.Parked && !Of<PingController>(spot.gameObject).Networkbeeping);
            HoldY(pads[n - 1], false); yield return Frames(4); yield return Press(pads[n - 1], GamepadButton.Start); yield return new WaitForSecondsRealtime(1f);
            HoldY(pads[n - 1], true); yield return Frames(12); Check("back in, it honks again: " + Honkers, Honkers == "P" + n); HoldY(pads[n - 1], false); yield return Frames(8);
            yield return ToRun(() => Enumerable.Range(1, n - 1).All(s => Crew.G[s].Alive)); yield return new WaitForSecondsRealtime(0.5f);
            yield return Horns("break room", pads);
            // The phone: nobody's while others play, player 1's again when they are alone.
            for (int s = 0; s < n; s++) { yield return Flick(s, 1); Check("controller " + (s + 1) + " gets no phone out", !Phone.tiptapOpen); }
            for (int s = n - 1; s > 0; s--) { Crew.G[s].Leave(); yield return Frames(2); }
            yield return new WaitForSecondsRealtime(0.5f); yield return Flick(0, 1); yield return new WaitForSecondsRealtime(0.6f); Check("alone, player 1 has the game's phone", Phone.tiptapOpen); yield return Shot("alone-phone");
            yield return Press(pads[1], GamepadButton.Start); yield return Until("player 2 back", () => Player2.Alive, 8); yield return new WaitForSecondsRealtime(0.8f);
            Check("somebody joins: it is put away, blur and sound too", !Phone.tiptapOpen && Phone.postVolume.weight < .1f && Phone.GetComponentsInChildren<UnityEngine.Video.VideoPlayer>(true).All(v => !v.isPlaying)); yield return Shot("joined");
            yield return Flick(0, 1); Check("and stays away", !Phone.tiptapOpen);
        }
    }
}
