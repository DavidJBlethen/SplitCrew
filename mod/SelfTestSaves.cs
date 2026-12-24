// Self-tests for Offline Play itself: S = save, achievements and the other ways to start a game; O = playing alone. Uses a stand-in save.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SplitCrew
{
    partial class SelfTest
    {
        static string SavePath { get { return (string)AccessTools.Method(typeof(SaveManager), "GetFilePath").Invoke(null, new object[] { 0 }); } }
        static string OnDisk { get { return File.Exists(SavePath) ? File.ReadAllText(SavePath) : ""; } }
        // The save without the time it was written.
        static string Stable(string s) { return System.Text.RegularExpressions.Regex.Replace(s, "\"timeStampTicks\":\\d+", ""); }
        static int Mark { get { return SaveManager.data == null ? -1 : (int)SaveManager.data.GetColorIndex(); } }
        static void SetMark(int i) { var m = AccessTools.Method(typeof(SaveData), "SetColorIndex"); m.Invoke(SaveManager.data, new[] { Convert.ChangeType(i, m.GetParameters()[0].ParameterType) }); }
        static bool Vanilla { get { return AggroInputManager.input.devices == null && AggroInputManager.input.asset.actionMaps.SelectMany(m => m.actions).All(a => a.bindingMask == null); } }

        IEnumerator ToTitle()
        {
            UnityEngine.SceneManagement.SceneManager.LoadScene("scene-title"); if (NetworkServer.active) NetworkManager.singleton.StopHost();
            yield return Until("title again", () => FindObjectOfType<Title>() != null && SaveManager.data != null && !SaveManager.isSaveLoading, 15);
            yield return new WaitForSecondsRealtime(1.5f);
        }

        IEnumerator ToRun(Func<bool> also)
        {
            AccessTools.Method(typeof(LobbyManager), "ServerStartContract").Invoke(FindObjectOfType<LobbyManager>(), new object[] { 0 });
            yield return Until("run", () => FindObjectOfType<ShiftManager>() != null && AggroInputManager.input.Game.enabled && NetworkClient.localPlayer != null && AggroInputManager.isPlayerInControl && also(), 25);
            yield return new WaitForSecondsRealtime(0.8f);
        }

        static void CrashOut(GameObject who)
        {
            var m = AccessTools.Method(typeof(PlayerStress), "LocalPlayerCrashOut");
            m.Invoke(Of<PlayerStress>(who), m.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray());
        }

        IEnumerator Saves()
        {
            string file = SavePath; SetMark(5); SaveManager.SaveGameImmediate();
            yield return Offline(Pads.P1); yield return Until("lobby", () => Lobby.Here, 15); yield return new WaitForSecondsRealtime(1f);
            Check("Offline Play goes on with the same save (color " + Mark + ")", Mark == 5 && SavePath == file);
            UnlockHats(6); SaveManager.SaveGameImmediate(); string before = OnDisk;
            yield return Press(Pads.P2, GamepadButton.Start); yield return new WaitForSecondsRealtime(0.3f); int hat = HatOf(1), color = ColorOf(1);
            yield return Press(Pads.P2, GamepadButton.DpadUp); yield return new WaitForSecondsRealtime(0.3f); yield return Press(Pads.P2, GamepadButton.DpadRight); yield return new WaitForSecondsRealtime(0.3f);
            SaveManager.SaveGameImmediate(); if (Stable(OnDisk) != Stable(before)) { L("before: " + before); L("after:  " + OnDisk); }
            Check("player 2's new hat and color leave player 1's save as it was (" + before.Length + " characters)", Crew.G[1].Parked && HatOf(1) != hat && ColorOf(1) != color && before.Length > 50 && Stable(OnDisk) == Stable(before));
            yield return ToRun(() => Player2.Alive);
            Session.Told.Clear(); CrashOut(Player2.Go); yield return new WaitForSecondsRealtime(0.3f);
            Check("player 2's crash-out does not count for player 1's account: " + string.Join(", ", Session.Told.Distinct().ToArray()), Session.Told.Contains("AddStat P2") && !Session.Told.Contains("AddStat P1"));
            Session.Told.Clear(); CrashOut(P1Go); yield return new WaitForSecondsRealtime(0.3f);
            Check("player 1's does", Session.Told.Contains("AddStat P1"));
            SetMark(6); SaveManager.SaveGame();
            yield return ToTitle(); Check("progress made together is in the save (color " + Mark + ")", Mark == 6 && !Session.Active && SavePath == file && !Crew.Expected && Vanilla);

            // The tutorial and online games are none of the mod's business.
            var t = FindObjectOfType<Title>(); yield return Press(Pads.P1, GamepadButton.LeftShoulder); t.OnTutorial();
            yield return Until("tutorial", () => UnityEngine.SceneManagement.SceneManager.GetSceneByName("scene-TutorialReal").isLoaded && NetworkClient.localPlayer != null, 25);
            yield return new WaitForSecondsRealtime(3f); L("tutorial: driving " + AggroInputManager.input.Game.enabled + ", in control " + AggroInputManager.isPlayerInControl); yield return Shot("tutorial"); yield return Press(Pads.P2, GamepadButton.Start); yield return new WaitForSecondsRealtime(0.8f);
            Check("tutorial: a second controller adds nobody", !Session.Active && !Crew.Expected && SplitUi.I.PromptText == "" && Vanilla); yield return Key1(Key.F9); Check("tutorial: F9 does nothing", !SplitUi.I.IsOpen);
        }

        IEnumerator Push(Gamepad pad, float secs)
        {
            float end = Time.realtimeSinceStartup + secs, side = 1; float turn = 0;
            while (Time.realtimeSinceStartup < end) { if (Time.realtimeSinceStartup > turn) { side = -side; turn = Time.realtimeSinceStartup + .4f; } InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = new Vector2(side, 0) }); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState()); yield return null; yield return null;
        }

        // One person, a keyboard and a controller: everything as in the game without the mod, until somebody else presses Start.
        IEnumerator Alone()
        {
            var pad = Pads.P1; var other = Pads.P2; InputSystem.RemoveDevice(other); var w = new WaitForSecondsRealtime(0.3f);
            // A real click on the menu entry, once the title listens.
            var title = FindObjectOfType<Title>(); yield return Until("the title taking input", () => AggroInputManager.HasControl(title), 10); yield return new WaitForSecondsRealtime(0.3f);
            var offline = (RectTransform)((Component)F(FindObjectOfType<Title>(), "hostGameButton")).transform.parent.GetChild(0); var canvas = offline.GetComponentInParent<Canvas>().rootCanvas;
            var at = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, offline.TransformPoint(offline.rect.center));
            yield return Click(at);
            yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1.2f);
            Check("started with a mouse click: keyboard and mouse are player 1, and the empty spot invites the controller (" + Cards.FootText(1) + ")", Plugin.P1Keyboard.Value && Pads.P2 == pad && Cards.FootText(1).Contains("START")); yield return Shot("lobby-alone");
            Check("the controller still works for player 1 too", AggroInputManager.input.devices == null);
            yield return Press(pad, GamepadButton.DpadDown); yield return w; Check("in the lobby's menu as well (" + AggroInputManager.mode + ", " + (Focus == null ? "none" : Focus.name) + ")", AggroInputManager.mode == Ctx.PadMode && Focus != null && !Crew.AnyIn);
            var pm = FindObjectOfType<PlayersManager>(); pm.proceedDuration = Short; Focus = Lm.firstSelectedButton; yield return w; yield return Press(pad, GamepadButton.South); yield return w;
            Check("clocking in alone needs nobody else", pm.GetAmIProceeding());
            yield return Until("run", () => FindObjectOfType<ShiftManager>() != null && AggroInputManager.input.Game.enabled && AggroInputManager.isPlayerInControl, 25); yield return w;
            Check("prepared for one, one full view", Prepared == 1 && !Crew.Expected && Camera.allCameras.Where(c => c.targetTexture != null).All(c => c.rect.width > .99f && c.rect.height > .99f));
            yield return Push(pad, 0.5f); L("prompt: " + SplitUi.I.PromptText); yield return new WaitForSecondsRealtime(2.2f);
            yield return Push(pad, 1.9f); Check("playing on with the controller makes it player 1's", !Plugin.P1Keyboard.Value && Pads.P1 == pad && Pads.P2 == null && SplitUi.I.PromptText == "" && Vanilla);
            yield return Press(pad, GamepadButton.Start); yield return new WaitForSecondsRealtime(0.8f); Check("so Start pauses", GameMenuUI.isOpen && !Crew.Expected); yield return Shot("pause-alone");
            yield return Press(pad, GamepadButton.East); yield return new WaitForSecondsRealtime(0.8f); Check("playing again", AggroInputManager.isPlayerInControl);
            // A tap on a key changes nothing, playing on with the keyboard does.
            yield return Key1(Key.D); Check("a tap on the keyboard changes nothing", !Plugin.P1Keyboard.Value);
            yield return new WaitForSecondsRealtime(2.4f); float end = Time.realtimeSinceStartup + 1.9f, turn = 0; bool d = false;
            while (Time.realtimeSinceStartup < end) { if (Time.realtimeSinceStartup > turn) { d = !d; turn = Time.realtimeSinceStartup + .4f; } InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(d ? Key.D : Key.A)); yield return null; }
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); yield return w;
            Check("playing on with the keyboard frees the controller (" + SplitUi.I.PromptText + ")", Plugin.P1Keyboard.Value && Pads.P2 == pad); yield return Shot("controller-free");
            yield return Press(pad, GamepadButton.Start); yield return Until("player 2 joins", () => Player2.Alive, 6); yield return w;
            Check("now Start joins, without a menu", !GameMenuUI.isOpen && AggroInputManager.isPlayerInControl && AggroInputManager.input.devices != null && AggroInputManager.mode == CorePatches.KeyboardMode && Prepared == 2);
            yield return new WaitForSecondsRealtime(0.5f); yield return Shot("two");
            float hold = Time.realtimeSinceStartup + 1.3f; while (Time.realtimeSinceStartup < hold) { InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.Select)); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState()); yield return w;
            Check("alone again: everything back to normal (expected=" + Crew.Expected + " devices=" + (AggroInputManager.input.devices == null ? "all" : string.Join(",", AggroInputManager.input.devices.Value.Select(dev => dev.name).ToArray())) + " prepared=" + Prepared + " menu=" + GameMenuUI.isOpen + ")", !Crew.Expected && AggroInputManager.input.devices == null && Prepared == 1 && !GameMenuUI.isOpen);
        }
    }
}
