// Only runs when SPLITCREW_TEST=1. Plays through title -> lobby -> run with two virtual pads.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SplitCrew
{
    // The two-player checks below were written for one extra player.
    static class Player2
    {
        public class Set { public bool Contains(int id) { var o = Resources.InstanceIDToObject(id); return Crew.SlotOf(o) == 1; } }
        public static readonly Set Owned = new Set();
        public static GameObject Go { get { return Crew.G[1].Go; } }
        public static bool Alive { get { return Crew.G[1].Alive; } }
    }

    partial class SelfTest : MonoBehaviour
    {
        string _dir;
        int _shot, _fail;

        static string _res;
        static void L(string s) { Plugin.Log.LogInfo("[TEST] " + s); File.AppendAllText(_res, Time.realtimeSinceStartup.ToString("F1") + "s " + s + "\n"); }

        void Check(string what, bool ok) { if (!ok) _fail++; L((ok ? "PASS " : "FAIL ") + what); }

        // The test window is usually not focused; do not let that pause input.
        static bool NoOverlay(IInputController __0) { return __0 == null || __0.GetType().Name != "OverlayInputController"; }

        // Several test copies run next to each other; the game would ignore controllers in all but the front one.
        static bool InFront() { return true; }
        static IEnumerable<CodeInstruction> AsIfInFront(IEnumerable<CodeInstruction> code)
        {
            var asks = AccessTools.PropertyGetter(typeof(Application), "isFocused");
            foreach (var c in code) { if (Equals(c.operand, asks)) c.operand = AccessTools.Method(typeof(SelfTest), "InFront"); yield return c; }
        }

        // Offline Play, chosen with that controller, or with the keyboard (null).
        IEnumerator Offline(Gamepad with)
        {
            if (with == null) yield return Key1(Key.K); else yield return Press(with, GamepadButton.LeftShoulder);
            FindObjectOfType<Title>().OnSinglePlayer();
        }

        IEnumerator Start()
        {
            _dir = Path.Combine(Paths.GameRootPath, "splitcrew-test" + Environment.GetEnvironmentVariable("SPLITCREW_PART"));
            Directory.CreateDirectory(_dir); _res = Path.Combine(_dir, "result.txt");
            Application.runInBackground = true;
            // The engine's own clock can run slow for a while after the screen changes its refresh rate. SPLITCREW_CLOCK=<part> does that on purpose: 60 frames a second that each count as 1/240 s.
            if (Environment.GetEnvironmentVariable("SPLITCREW_CLOCK") == Environment.GetEnvironmentVariable("SPLITCREW_PART")) Time.captureDeltaTime = 1f / 240;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Plugin.Harmony.Patch(AccessTools.Method(typeof(AggroInputManager), "PushController"), new HarmonyMethod(typeof(SelfTest), "NoOverlay"));
            Plugin.Harmony.Patch(AccessTools.Method(typeof(AggroInputManager), "Update"), null, null, new HarmonyMethod(typeof(SelfTest), "AsIfInFront"));
            StartCoroutine(Watchdog());

            if (Environment.GetEnvironmentVariable("SPLITCREW_HIDE") == "1") HideNames();
            yield return Until("title", () => FindObjectOfType<Title>() != null, 60);
            yield return new WaitForSecondsRealtime(1);
            // Report real controllers, then take them out so they cannot disturb the simulated ones.
            foreach (var d in InputSystem.devices.Where(d => d is Gamepad || d is Joystick).ToArray())
            {
                L("REAL device: " + d.displayName + " layout=" + d.layout + " gamepad=" + (d is Gamepad) + " updated=" + d.wasUpdatedThisFrame + (d is Gamepad ? " stick=" + ((Gamepad)d).leftStick.ReadValue() + " pressed=[" + string.Join(" ", ((Gamepad)d).allControls.OfType<UnityEngine.InputSystem.Controls.ButtonControl>().Where(b => b.isPressed).Select(b => b.path + "=" + b.ReadValue().ToString("F2")).ToArray()) + "]" : ""));
                InputSystem.RemoveDevice(d);
            }
            InputSystem.AddDevice<Gamepad>("TestPad1");
            bool kb = Environment.GetEnvironmentVariable("SPLITCREW_PART") == "K";
            Plugin.Stacked.ConfigFile.SaveOnConfigSet = false; Plugin.P1Keyboard.Value = kb;
            if (!kb) InputSystem.AddDevice<Gamepad>("TestPad2");
            yield return new WaitForSecondsRealtime("LVRYOHMJIEGWZQPX".Contains(Environment.GetEnvironmentVariable("SPLITCREW_PART") ?? "-") ? 1 : 3);
            yield return Shot("title");
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "S") { yield return Saves(); Finish("completed"); yield break; }
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "T") { yield return Three(); Finish("completed"); yield break; }
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "U") { yield return UiCheck(); Finish("completed"); yield break; }
            string part = Environment.GetEnvironmentVariable("SPLITCREW_PART");
            if (part == "O") { yield return Alone(); Finish("completed"); yield break; }
            if (part == "L") { yield return LobbyPart(); Finish("completed"); yield break; }
            if (part == "Y") { yield return KeyboardLobbyPart(); Finish("completed"); yield break; }
            if (part == "V") { yield return VotePart(); Finish("completed"); yield break; }
            if (part == "R") { yield return ReportPart(); Finish("completed"); yield break; }
            if (part == "G" || part == "W") { yield return Gallery(); Finish("completed"); yield break; }
            if (part == "Z") { yield return ZoomPart(); Finish("completed"); yield break; }
            if (part == "Q") { yield return MotionPart(); Finish("completed"); yield break; }
            if (part == "P" || part == "X") { yield return ShopPart(); Finish("completed"); yield break; }
            if (part == "H") { yield return HornPart(); Finish("completed"); yield break; }
            if (part == "M" || part == "J" || part == "I" || part == "E") { yield return PausePart(part == "J" || part == "E", part == "I" || part == "E"); Finish("completed"); yield break; }
            if (kb) { yield return Press(Pads.P2, GamepadButton.DpadDown); yield return new WaitForSecondsRealtime(0.4f); L("mode after using the controller on the title: " + AggroInputManager.mode); }
            yield return Offline(kb ? null : Pads.P1);

            yield return Until("lobby", () => FindObjectOfType<LobbyManager>() != null && NetworkClient.localPlayer != null, 60);
            yield return new WaitForSecondsRealtime(2);
            yield return Shot("lobby");
            AccessTools.Method(typeof(LobbyManager), "ServerStartContract").Invoke(FindObjectOfType<LobbyManager>(), new object[] { 0 });

            yield return Until("run", () => NetworkClient.localPlayer != null && NetworkClient.localPlayer.GetComponent<VehicleController>() != null, 60);
            yield return Until("driving input", () => AggroInputManager.input.Game.enabled, 60);
            yield return new WaitForSecondsRealtime(1);
            yield return Shot("breakroom-solo");
            Describe();

            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "N") { yield return Meters("solo"); }
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "F") { yield return Four(); Finish("completed"); yield break; }
            yield return Press(Pads.P2, GamepadButton.Start);
            yield return Until("player 2", () => Player2.Alive, 10);
            Check("player 2 joined", Player2.Alive);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("breakroom-split");
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "N") { yield return Meters("split"); Finish("completed"); yield break; }
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "P") { yield return Perf(); Finish("completed"); yield break; }
            if (kb) { yield return KeyboardCheck(); yield return MouseAndKeys(); yield return Dropouts(); Finish("completed"); yield break; }
            if (Environment.GetEnvironmentVariable("SPLITCREW_PART") == "B") { yield return Stress(); yield return WinShift(); Finish("completed"); yield break; }
            yield return DriveBoth("break room");
            if (Environment.GetEnvironmentVariable("SPLITCREW_QUICK") == "1") { Finish("quick"); yield break; }

            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(FindObjectOfType<ShiftManager>(), null);
            yield return Until("fade out", () => !AggroInputManager.input.Game.enabled, 15);
            yield return Until("shift input", () => AggroInputManager.input.Game.enabled, 60);
            yield return new WaitForSecondsRealtime(2);
            Check("player 2 present in shift", Player2.Alive);
            float gap = Vector3.Distance(NetworkClient.localPlayer.transform.position, Player2.Go.transform.position);
            L("distance between players in shift: " + gap.ToString("F1"));
            Check("player 2 moved to the warehouse too", gap < 40f);
            yield return Shot("shift-split");
            yield return DriveBoth("shift");
            yield return Shot("shift-after-driving");
            yield return Grab();
            yield return Boost();
            yield return Stress();
            yield return LeaveRejoin();

            Finish("completed");
        }

        // Put player 2 in front of a pallet box and press its grab button.
        IEnumerator Grab()
        {
            var me = Player2.Go.transform;
            var box = FindObjectsOfType<Grabbable>().Where(g => g.isActiveAndEnabled && g.transform.position.y < 1f)
                .OrderBy(g => (g.transform.position - me.position).sqrMagnitude).FirstOrDefault();
            if (box == null) { Check("a box exists", false); yield break; }
            var dir = me.position - box.transform.position; dir.y = 0; dir = Mathf.Abs(dir.x) > Mathf.Abs(dir.z) ? new Vector3(Mathf.Sign(dir.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(dir.z));
            var spot = box.transform.position + dir * 2.2f; spot.y = 0;
            Player2.Go.GetComponent<NetworkTransformBase>().ServerTeleport(spot, Quaternion.LookRotation(-dir));
            yield return new WaitForSecondsRealtime(0.7f);
            var ctl = Pads.Input(1).Game.GrabRelease.controls.FirstOrDefault(c => c.device == Pads.P2);
            L("grab button: " + (ctl == null ? "none" : ctl.path));
            yield return Tap(ctl);
            yield return new WaitForSecondsRealtime(1.2f);
            var g2 = Player2.Go.GetComponentInChildren<PlayerGrabber>(true).grabState; var g1 = NetworkClient.localPlayer.GetComponentInChildren<PlayerGrabber>(true).grabState;
            L("grab state: P1=" + g1 + " P2=" + g2 + " (box " + box.name + ")");
            Check("only P2 grabbed", g2.ToString() != g1.ToString());
            yield return Shot("p2-grab");
        }

        static T Of<T>(GameObject g) where T : Component { return g.GetComponentInChildren<T>(true); }
        static GameObject P1Go { get { return NetworkClient.localPlayer.gameObject; } }

        IEnumerator Boost()
        {
            Of<PlayerGrabber>(Player2.Go).RequestPlayerDropBoxes(false, false, false);
            var n2 = Of<NitroController>(Player2.Go); var n1 = Of<NitroController>(P1Go);
            n2.nitroCharges = 1; yield return null;
            bool a2 = false, a1 = false;
            var ctl = Pads.Input(1).Game.Gas.controls.FirstOrDefault(c => c.device == Pads.P2);
            L("boost button: " + (ctl == null ? "none" : ctl.path));
            StartCoroutine(Tap(ctl));
            float end = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < end) { a2 |= n2.nitroActiveSync; a1 |= n1.nitroActiveSync; yield return null; }
            L("boost active: P1=" + a1 + " P2=" + a2);
            Check("P2 boost button boosts only P2", a2 && !a1);
        }

        IEnumerator Stress()
        {
            var s2 = Of<PlayerStress>(Player2.Go); var s1 = Of<PlayerStress>(P1Go);
            float b1 = s1.stressNormalizedValue, b2 = s2.stressNormalizedValue;
            s2.RequestBumpStress(); yield return new WaitForSecondsRealtime(0.4f);
            L("stress P1 " + b1.ToString("F2") + "->" + s1.stressNormalizedValue.ToString("F2") + ", P2 " + b2.ToString("F2") + "->" + s2.stressNormalizedValue.ToString("F2"));
            Check("bump stresses only P2", s2.stressNormalizedValue > b2 && s1.stressNormalizedValue <= b1 + 0.01f);
            float t1 = (float)F(Of<PlayerStressVisual>(P1Go), "stressScreenEffectTime"), t2 = (float)F(Of<PlayerStressVisual>(Player2.Go), "stressScreenEffectTime");
            L("time since stress flash: P1=" + t1.ToString("F1") + " P2=" + t2.ToString("F1"));
            Check("only P2 gets the stress flash", t2 < 1f && t1 > 1f);
            yield return Shot("p2-stress");
        }

        IEnumerator LeaveRejoin()
        {
            float end = Time.realtimeSinceStartup + 1.4f;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(Pads.P2, new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.Select)); yield return null; }
            InputSystem.QueueStateEvent(Pads.P2, new GamepadState()); yield return new WaitForSecondsRealtime(0.3f);
            Check("view is full screen again", Camera.allCameras.Where(c => c.targetTexture != null).All(c => c.rect.width > 0.99f && c.rect.height > 0.99f));
            Check("P2 left", !Player2.Alive && Player2.Go == null);
            yield return Shot("after-leave");
            Plugin.Stacked.ConfigFile.SaveOnConfigSet = false; Plugin.Stacked.Value = true;
            yield return Press(Pads.P2, GamepadButton.Start);
            yield return Until("rejoin", () => Player2.Alive, 5);
            Check("rejoined in player 1's room", Vector3.Distance(P1Go.transform.position, Player2.Go.transform.position) < 40f);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("rejoin-stacked");
            Plugin.Stacked.Value = false;
            yield return DriveBoth("rejoined");
            // Same check with the forklifts well apart, so nothing can be shoved.
            var far = P1Go.transform.position + new Vector3(-7f, 0f, 4f);
            Player2.Go.GetComponent<NetworkTransformBase>().ServerTeleport(far, Player2.Go.transform.rotation);
            P1Go.GetComponent<NetworkTransformBase>().ServerTeleport(P1Go.transform.position + new Vector3(0f, 0f, 5f), P1Go.transform.rotation);
            yield return new WaitForSecondsRealtime(1f);
            yield return DriveBoth("rejoined, apart");
        }

        // Break room -> shift -> win -> next break room, with player 2 along for all of it.
        // Player 1 presses A and LB through the results and hazard screens.
        IEnumerator Wiggle() { while (true) { InputSystem.QueueDeltaStateEvent(Mouse.current.delta, new Vector2(6, 4)); yield return null; } }

        static string F(Type t) { return "enabled:" + AccessTools.Property(t, "enabled").GetValue(null, null); }
        static void ModeSaid(object[] __args) { var __0 = __args[0]; if (!AggroInputManager.mode.Equals(__0)) L("MODE -> " + __0 + " key=" + (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) + " click=" + (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) + " focused=" + Application.isFocused); }

        IEnumerator Mash(ShiftManager sm)
        {
            for (int i = 0; i < 30 && !sm.GetShiftPhase().ToString().Contains("Break"); i++)
            {
                var pad = Pads.P1; var btn = i % 2 == 0 ? pad.buttonSouth : pad.leftShoulder; int seen = 0, ups = 0; string cur = "";
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(i % 2 == 0 ? GamepadButton.South : GamepadButton.LeftShoulder));
                // The hazard vote needs player 2 as well.
                if (Pads.P2 != null) { InputSystem.QueueStateEvent(Pads.P2, new GamepadState().WithButton(i % 2 == 0 ? GamepadButton.South : GamepadButton.LeftShoulder)); }
                for (int k = 0; k < 3; k++) { yield return null; if (btn.wasPressedThisFrame) seen++; if (btn.isPressed) ups++; cur += (Gamepad.current == null ? "none" : Gamepad.current.name) + " "; if (k == 1) InputSystem.QueueStateEvent(pad, new GamepadState()); }
                if (Pads.P2 != null) InputSystem.QueueStateEvent(Pads.P2, new GamepadState());
                L("press " + i + " seen=" + seen + " held=" + ups + " current=" + cur + "P1=" + pad.name + " added=" + pad.added + " on=" + pad.enabled + " shared=" + Pads.Shared + " mode=" + AggroInputManager.mode + " focused=" + Application.isFocused + " p2ctx=" + (Ctx.Cur > 0) + " dt=" + Time.unscaledDeltaTime.ToString("F3") + " manager=" + F(typeof(AggroInputManager)));
                if (i == 5 || i == 12) { L("phase=" + sm.GetShiftPhase() + " mode=" + AggroInputManager.mode); yield return Shot("results"); }
                yield return new WaitForSecondsRealtime(0.8f);
            }
        }

        IEnumerator WinShift()
        {
            var sm = FindObjectOfType<ShiftManager>();
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(sm, null);
            yield return Until("fade out", () => !AggroInputManager.input.Game.enabled, 15);
            yield return Until("shift input", () => AggroInputManager.input.Game.enabled, 20);
            yield return new WaitForSecondsRealtime(1.5f);
            // Setup phase first, then the real shift; only the latter can be won.
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(sm, null);
            yield return Until("shift phase", () => sm.GetShiftPhase().ToString() == "Shift", 10);
            yield return new WaitForSecondsRealtime(1);
            var win = AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdWinShift");
            win.Invoke(sm, new object[] { Enum.GetValues(win.GetParameters()[0].ParameterType).GetValue(0) });
            yield return new WaitForSecondsRealtime(2); yield return Shot("winning");
            // The real mouse flips the game to keyboard prompts, so it is ignored here; "wiggle" checks exactly that case.
            if (Environment.GetEnvironmentVariable("SPLITCREW_WIGGLE") == "1") StartCoroutine(Wiggle()); else InputSystem.DisableDevice(Mouse.current);
            Plugin.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AggroInputManager), "ChangeMode"), new HarmonyMethod(typeof(SelfTest), "ModeSaid"));
            StartCoroutine(Mash(sm));
            yield return Until("back in break room", () => sm.GetShiftPhase().ToString().Contains("Break") && AggroInputManager.input.Game.enabled, 30);
            yield return new WaitForSecondsRealtime(1.5f);
            L("phase=" + sm.GetShiftPhase() + " P1=" + P1Go.transform.position + " P2=" + (Player2.Go == null ? "none" : Player2.Go.transform.position.ToString()));
            Check("P2 back in the break room with P1", Player2.Alive && Vector3.Distance(P1Go.transform.position, Player2.Go.transform.position) < 40f);
            yield return Shot("next-breakroom");
            yield return DriveBoth("next break room");
        }

        static object F(object o, string n) { var f = AccessTools.Field(o.GetType(), n); return f == null ? "?" : f.GetValue(o); }

        static string State(GameObject g)
        {
            var v = g.GetComponent<VehicleController>(); var rb = g.GetComponent<Rigidbody>(); var fx = Of<PlayerEffects>(g);
            object i = F(v, "input");
            return "acc=" + F(i, "acceleration") + " brake=" + F(i, "brake") + " travel=" + F(v, "travelSign") + " ground=" + F(v, "groundTraction") + " turn=" + F(v, "turnTraction") + " speedMul=" + fx.GetVehicleSpeedMultiplier()
                + " crash=" + F(v, "_crashingOut") + " drift=" + F(v, "drifting") + " vel=" + rb.velocity.magnitude.ToString("F2") + " sleep=" + rb.IsSleeping() + " detect=" + rb.detectCollisions + " yaw=" + g.transform.eulerAngles.y.ToString("F0") + " pos=" + g.transform.position + " fdt=" + Time.fixedDeltaTime + " enabled=" + v.enabled;
        }

        IEnumerator Diagnose()
        {
            for (int n = 0; n < 5; n++)
            {
                StartCoroutine(Hold(Pads.P2, new Vector2(-1, 0), 0.4f));
                yield return new WaitForSecondsRealtime(0.15f); L("diag P2 " + State(Player2.Go));
                yield return new WaitForSecondsRealtime(0.2f); L("diag P2 " + State(Player2.Go));
                yield return new WaitForSecondsRealtime(0.35f);
            }
            StartCoroutine(Hold(Pads.P1, new Vector2(-1, 0), 0.4f));
            yield return new WaitForSecondsRealtime(0.3f); L("diag P1 " + State(P1Go));
            yield return new WaitForSecondsRealtime(0.4f);
        }

        IEnumerator Tap(InputControl c)
        {
            if (c == null) yield break;
            UnityEngine.InputSystem.LowLevel.InputEventPtr ptr;
            using (StateEvent.From(c.device, out ptr)) { ((InputControl<float>)c).WriteValueIntoEvent(1f, ptr); InputSystem.QueueEvent(ptr); }
            yield return null; yield return null;
            InputSystem.QueueStateEvent((Gamepad)c.device, new GamepadState()); yield return null;
        }

        float _leak, _leak1, _gap; bool _watch;
        void Update()
        {
            if (!_watch || !Player2.Alive) return;
            _leak1 = Mathf.Max(_leak1, AggroInputManager.input.Game.Steering.ReadValue<Vector2>().magnitude);
            // What player 2's vehicle would actually read, i.e. through the switch.
            Ctx.Push(1);
            try { _leak = Mathf.Max(_leak, AggroInputManager.input.Game.Steering.ReadValue<Vector2>().magnitude); } finally { Ctx.Pop(); }
            _gap = Mathf.Min(_gap, Vector3.Distance(P1Go.transform.position, Player2.Go.transform.position));
        }

        // Frame time for 1, 2 and 4 views of a real shift, uncapped, at 1080p.
        IEnumerator Perf()
        {
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(FindObjectOfType<ShiftManager>(), null);
            yield return Until("fade out", () => !AggroInputManager.input.Game.enabled, 15);
            yield return Until("shift input", () => AggroInputManager.input.Game.enabled, 20);
            Screen.SetResolution(1920, 1080, false);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return new WaitForSecondsRealtime(3);
            L("gpu=" + SystemInfo.graphicsDeviceName + " cpu=" + SystemInfo.processorType + " screen=" + Screen.width + "x" + Screen.height + " renderScale=" + Options.renderScale);
            for (int round = 1; round <= 2; round++)
            {
                yield return Measure("2 views, round " + round);
                var extra = new System.Collections.Generic.List<GameObject>();
                var src = Camera.allCameras.First(c => View.SlotOf(c) == 1);
                for (int i = 0; i < 2; i++)
                {
                    var c = Instantiate(src.gameObject).GetComponent<Camera>();
                    c.transform.position = src.transform.position + new Vector3(i == 0 ? -6 : 6, 0, 5);
                    extra.Add(c.gameObject);
                }
                _quad = extra; yield return null; yield return null;
                yield return Measure("4 views, round " + round);
                if (round == 1) yield return Shot("four-views");
                _quad = null; foreach (var g in extra) Destroy(g);
                src.gameObject.SetActive(false); _solo = true; yield return null; yield return null;
                yield return Measure("1 view, round " + round);
                _solo = false; src.gameObject.SetActive(true); yield return null; yield return null;
            }
        }

        System.Collections.Generic.List<GameObject> _quad; bool _solo;
        void LateUpdate()
        { if (!Application.isFocused) _blind += Time.unscaledDeltaTime; _clock += Time.timeScale > .99f ? Time.deltaTime : Time.unscaledDeltaTime; if (_clockFrom == 0) { _clockFrom = Time.realtimeSinceStartup; _clock = 0; } if (!Front()) _behind += Time.unscaledDeltaTime;
            if (_quad == null && !_solo) return;
            var cams = Camera.allCameras.Where(c => c.targetTexture != null).ToArray();
            if (_solo) { foreach (var c in cams) c.rect = new Rect(0, 0, 1, 1); return; }
            for (int i = 0; i < cams.Length && i < 4; i++) cams[i].rect = new Rect((i % 2) * .5f, (i / 2) * .5f, .5f, .5f);
        }

        IEnumerator Measure(string what)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            int views = Camera.allCameras.Count(c => c.targetTexture != null);
            var t = new System.Collections.Generic.List<float>(); float end = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < end) { t.Add(Time.unscaledDeltaTime * 1000f); yield return null; }
            t.Sort();
            L(what + ": cameras=" + views + " avg=" + t.Average().ToString("F2") + "ms (" + (1000f / t.Average()).ToString("F0") + " fps) median=" + t[t.Count / 2].ToString("F2") + "ms p99=" + t[(int)(t.Count * .99f)].ToString("F2") + "ms");
        }

        IEnumerator KeyboardCheck()
        {
            Check("one controller, and it is player 2's", Gamepad.all.Count == 1 && Pads.P1 == null && Pads.P2 != null);
            var a = P1Go.transform; var b = Player2.Go.transform;
            Vector3 a0 = a.position, b0 = b.position;
            yield return Hold(Pads.P2, new Vector2(0, -1), 1.2f);
            float a1 = Vector3.Distance(a0, a.position), b1 = Vector3.Distance(b0, b.position);
            L("P2 stick: P1 moved " + a1.ToString("F2") + ", P2 moved " + b1.ToString("F2") + ", P1 mode=" + AggroInputManager.mode);
            Check("controller moves only P2", b1 > 0.5f && a1 < 0.3f);
            Check("P1 stays in keyboard mode", (int)AggroInputManager.mode == 1);
            yield return new WaitForSecondsRealtime(1f);
            L("P1 steering keys: " + string.Join(", ", AggroInputManager.input.Game.Steering.controls.Select(c => c.path).ToArray()));
            a0 = a.position; b0 = b.position;
            float end = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.W)); yield return null; }
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            a1 = Vector3.Distance(a0, a.position); b1 = Vector3.Distance(b0, b.position);
            L("W key: P1 moved " + a1.ToString("F2") + ", P2 moved " + b1.ToString("F2"));
            Check("keyboard moves only P1", a1 > 0.5f && b1 < 0.3f);
            yield return Shot("keyboard");
        }

        IEnumerator DriveBoth(string where)
        {
            if (!Player2.Alive) yield break;
            var a = NetworkClient.localPlayer.transform; var b = Player2.Go.transform;
            Vector3 a0 = a.position, b0 = b.position;
            _leak1 = 0f; _gap = 99f; _watch = true;
            yield return Hold(Pads.P2, new Vector2(0, -1), 1.2f);
            _watch = false;
            float a1 = Vector3.Distance(a0, a.position), b1 = Vector3.Distance(b0, b.position);
            L(where + " P2 stick only: P1 moved " + a1.ToString("F2") + ", P2 moved " + b1.ToString("F2"));
            L(where + " meanwhile: P1 input=" + _leak1.ToString("F2") + ", closest gap=" + _gap.ToString("F2"));
            Check(where + ": P2 pad moves only P2", b1 > 0.5f && _leak1 == 0f && (a1 < 0.3f || _gap < 2.5f));
            yield return new WaitForSecondsRealtime(1.5f);
            L(where + " before P1 drives: P2 speed=" + b.GetComponent<Rigidbody>().velocity.magnitude.ToString("F2") + " touching=" + string.Join(",", Physics.OverlapSphere(b.position, 2f).Where(c => c.attachedRigidbody != null && c.attachedRigidbody != b.GetComponent<Rigidbody>()).Select(c => c.attachedRigidbody.name + ":" + c.attachedRigidbody.velocity.magnitude.ToString("F1")).Distinct().ToArray()));
            a0 = a.position; b0 = b.position;
            _leak = 0f; _gap = 99f; _watch = true;
            yield return Hold(Pads.P1, new Vector2(0, -1), 1.2f);
            _watch = false;
            a1 = Vector3.Distance(a0, a.position); b1 = Vector3.Distance(b0, b.position);
            L(where + " P1 stick only: P1 moved " + a1.ToString("F2") + ", P2 moved " + b1.ToString("F2"));
            L(where + " meanwhile: P2 input=" + _leak.ToString("F2") + ", closest gap=" + _gap.ToString("F2"));
            // Forklifts can shove each other, so a moved P2 only counts as a leak if it had input or was not touched.
            Check(where + ": P1 pad moves only P1", a1 > 0.5f && _leak == 0f && (b1 < 0.3f || _gap < 2.5f));
        }

        IEnumerator Hold(Gamepad pad, Vector2 stick, float secs)
        {
            float end = Time.realtimeSinceStartup + secs;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = stick }); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }

        IEnumerator Press(Gamepad pad, GamepadButton b)
        {
            if (pad == null) { Check("pad exists", false); yield break; }
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b)); yield return null; yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState()); yield return null;
        }

        IEnumerator Until(string what, Func<bool> f, float secs)
        {
            float end = Time.realtimeSinceStartup + secs;
            while (!f()) { if (Time.realtimeSinceStartup > end) { Check("reached " + what, false); Finish("timeout: " + what); yield break; } yield return null; }
            L("reached " + what);
        }

        IEnumerator Shot(string n)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, (++_shot).ToString("00") + "-" + n + ".png"));
            yield return null; yield return null;
        }

        static string PathOf(Transform t) { return t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name; }

        void Describe()
        {
            foreach (var c in Camera.allCameras) L("CAM " + PathOf(c.transform) + " depth=" + c.depth + " mask=" + c.cullingMask.ToString("x") + " target=" + c.targetTexture + " ortho=" + c.orthographic);
            foreach (var c in FindObjectsOfType<Canvas>().Where(x => x.isRootCanvas)) L("CANVAS " + PathOf(c.transform) + " mode=" + c.renderMode + " cam=" + c.worldCamera + " order=" + c.sortingOrder);
            foreach (var t in new[] { typeof(PlayerStressUI), typeof(PlayerStressBarUI), typeof(NitroUI), typeof(NitroHintUI), typeof(HotkeyHintsUI), typeof(PlayerFloaterUI) })
                foreach (var o in FindObjectsOfType(t)) L("UI " + t.Name + " @ " + PathOf(((Component)o).transform));
        }

        static GameObject Entry() { return Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>().Where(b => b.name == "Splitscreen" && b.gameObject.scene.IsValid()).Select(b => b.gameObject).FirstOrDefault(); }
        static GameObject Focus { get { return UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject; } set { UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(value); } }
        static int Prepared { get { return (int)F(FindObjectOfType<ShiftManager>(), "_serverPlayerCount"); } }

        // Drives the whole splitscreen UI with the controllers, from the title screen on.
        IEnumerator Key1(Key k)
        {
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(k)); yield return null; yield return null;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); yield return new WaitForSecondsRealtime(0.25f);
        }

        IEnumerator Click(Vector2 at)
        {
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = at }); yield return null; yield return null;
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = at }.WithButton(MouseButton.Left)); yield return null; yield return null;
            InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = at }); yield return new WaitForSecondsRealtime(0.25f);
        }

        // Either controller drops out and comes back; nobody may end up with the other one's forklift.
        IEnumerator Dropouts()
        {
            var w = new WaitForSecondsRealtime(0.3f);
            Plugin.P1Keyboard.Value = false; yield return w;
            var a = Pads.P1; var b = InputSystem.AddDevice<Gamepad>("TestPad2"); yield return w;
            Check("second controller goes to player 2", Pads.P1 == a && Pads.P2 == b);
            yield return Press(b, GamepadButton.Start); yield return Until("player 2 in", () => Player2.Alive, 5); yield return w;
            InputSystem.RemoveDevice(a); yield return w;
            Check("player 1 drops: player 2 keeps their controller", Pads.P2 == b && Pads.P1 == null && Player2.Alive);
            InputSystem.AddDevice(a); yield return w;
            Check("player 1 returns", Pads.P1 == a && Pads.P2 == b);
            InputSystem.RemoveDevice(b); yield return w;
            Check("player 2 drops: player 1 keeps theirs", Pads.P1 == a && Pads.P2 == null && Player2.Alive);
            yield return Shot("p2-disconnected");
            InputSystem.AddDevice(b); yield return w;
            Check("player 2 returns", Pads.P1 == a && Pads.P2 == b);
            yield return DriveBoth("after dropouts");
        }

        // Keyboard and mouse use of the panel, the hotkeys, and the one-controller prompts.
        IEnumerator MouseAndKeys()
        {
            var ui = SplitUi.I;
            yield return Key1(Key.F9); Check("F9 opens the panel", ui.IsOpen);
            Check("driving is off while the panel is open", !AggroInputManager.input.Game.enabled);
            var row = (RectTransform)GameObject.Find("Row Split").transform;
            Vector2 right = RectTransformUtility.WorldToScreenPoint(null, row.TransformPoint(new Vector3(row.rect.width * 0.4f, row.rect.center.y, 0)));
            yield return Click(right); Check("mouse click changes the split", Plugin.Stacked.Value);
            yield return Shot("panel-mouse");
            yield return Key1(Key.LeftArrow); Check("arrow key changes it back", !Plugin.Stacked.Value);
            yield return Key1(Key.Escape); yield return new WaitForSecondsRealtime(0.3f);
            Check("Esc closes only the panel", !ui.IsOpen && AggroInputManager.isPlayerInControl && !GameMenuUI.isOpen);
            var pad = Pads.P2;
            float end = Time.realtimeSinceStartup + 0.6f; string held = "";
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.Select)); held = ui.PromptText; yield return null; }
            Check("hold-to-leave prompt shown", held == "Keep holding to leave" && Player2.Alive);
            end = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.Select)); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState()); yield return new WaitForSecondsRealtime(0.3f);
            Check("player 2 left", !Player2.Alive);
            yield return Key1(Key.F8);
            Check("F8 off: the controller is player 1's, nobody to invite", !Plugin.P1Keyboard.Value && Pads.P1 == pad && Pads.P2 == null && ui.PromptText == "");
            yield return Shot("one-controller");
            yield return Key1(Key.F8); Check("F8 on: the controller is player 2's", Plugin.P1Keyboard.Value && Pads.P2 == pad && ui.PromptText.Contains("START"));
        }

        IEnumerator UiCheck()
        {
            var ui = SplitUi.I; var wait = new WaitForSecondsRealtime(0.25f);
            var host = (UnityEngine.UI.Button)F(FindObjectOfType<Title>(), "hostGameButton"); var offline = host.transform.parent.GetChild(0).gameObject;
            Check("the title menu is the game's own: " + string.Join(", ", host.transform.parent.Cast<Transform>().Select(t => t.name).ToArray()), Entry() == null && !ui.IsOpen);
            yield return Key1(Key.F9); Check("F9 does nothing at the title", !ui.IsOpen);
            // The second controller chooses Offline Play, so its owner is player 1.
            var a = InputSystem.devices.First(d => d.name == "TestPad1") as Gamepad; var b = InputSystem.devices.First(d => d.name == "TestPad2") as Gamepad;
            for (int i = 0; i < 8 && Focus != offline; i++) { yield return Press(b, i % 2 == 0 ? GamepadButton.DpadUp : GamepadButton.DpadDown); yield return wait; }
            Check("reached Offline Play with the D-pad", Focus == offline); yield return Shot("title-offline");
            yield return Press(b, GamepadButton.South);
            yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1.2f);
            Check("the one who chose Offline Play is player 1", Session.Active && !Plugin.P1Keyboard.Value && Pads.P1 == b && Pads.P2 == a);
            yield return Press(b, GamepadButton.Start); yield return new WaitForSecondsRealtime(0.8f);
            Check("their Start opens the menu, as always", GameMenuUI.isOpen && !Crew.AnyIn);
            for (int i = 0; i < 6 && (Focus == null || Focus.name != "Splitscreen"); i++) { yield return Press(b, GamepadButton.DpadDown); yield return wait; }
            Check("with a Splitscreen entry in the lobby too", Focus != null && Focus.name == "Splitscreen"); yield return Shot("lobby-menu");
            yield return Press(b, GamepadButton.East); yield return new WaitForSecondsRealtime(0.8f); Check("menu closed", !GameMenuUI.isOpen && Lobby.HasControl);
            yield return Press(a, GamepadButton.Start); yield return wait;
            Check("the other one's Start joins, without a menu", Crew.G[1].Parked && !GameMenuUI.isOpen);
            yield return new WaitForSecondsRealtime(1f);
            AccessTools.Method(typeof(LobbyManager), "ServerStartContract").Invoke(FindObjectOfType<LobbyManager>(), new object[] { 0 });
            yield return Until("player 2 came along", () => Player2.Alive && AggroInputManager.input.Game.enabled, 20);
            yield return new WaitForSecondsRealtime(1.2f);
            L("prepared for " + Prepared + " players, warehouse " + F(FindObjectOfType<WarehouseManager>(), "_serverPlayerCount") + ", difficulty x" + GameUtil.GetDifficultyMultiplier());
            Check("shift prepared for two players", Prepared == 2);
            yield return Shot("joined");

            var open = AggroInputManager.input.Game.Get().actions.Concat(AggroInputManager.input.asset.actionMaps.SelectMany(m => m.actions)).First(x => x.name.Replace(" ", "") == "OpenGameMenu").controls.FirstOrDefault(c => c.device == Pads.P1);
            L("pause button: " + (open == null ? "none" : open.path));
            yield return Tap(open); yield return new WaitForSecondsRealtime(1f);
            Check("pause menu open", GameMenuUI.isOpen);
            for (int i = 0; i < 6 && (Focus == null || Focus.name != "Splitscreen"); i++) { yield return Press(Pads.P1, GamepadButton.DpadDown); yield return wait; }
            Check("pause menu has a Splitscreen entry", Focus != null && Focus.name == "Splitscreen");
            yield return Shot("pause");
            yield return Press(Pads.P1, GamepadButton.South); yield return wait;
            Check("panel opens from pause", ui.IsOpen);
            for (int i = 0; i < 6 && ui.Selected != 2; i++) { yield return Press(Pads.P1, GamepadButton.DpadDown); yield return wait; }
            yield return Press(Pads.P2, GamepadButton.DpadRight); yield return wait; Check("split changed to top / bottom, by either controller", Plugin.Stacked.Value);
            yield return Press(Pads.P1, GamepadButton.DpadLeft); yield return wait; Check("and back", !Plugin.Stacked.Value);
            for (int i = 0; i < 6 && ui.Selected != 4; i++) { yield return Press(Pads.P1, GamepadButton.DpadDown); yield return wait; }
            int color = Crew.Color(1); yield return Press(Pads.P1, GamepadButton.DpadRight); yield return wait; Check("color changed", Crew.Color(1) != color);
            for (int i = 0; i < 6 && ui.Selected != 6; i++) { yield return Press(Pads.P1, GamepadButton.DpadDown); yield return wait; }
            yield return Shot("panel-run");
            yield return Press(Pads.P1, GamepadButton.South); yield return wait;
            Check("panel removes player 2", !Player2.Alive);
            Check("shift prepared for one player again", Prepared == 1);
            L("difficulty x" + GameUtil.GetDifficultyMultiplier());
            yield return Press(Pads.P1, GamepadButton.East); yield return wait;
            Check("B returns to the pause menu", !ui.IsOpen && GameMenuUI.isOpen);
            yield return Press(Pads.P1, GamepadButton.East); yield return new WaitForSecondsRealtime(1f);
            Check("game has control again", AggroInputManager.isPlayerInControl && AggroInputManager.input.Game.enabled);
            L("prompt: " + ui.PromptText);
            Check("join prompt shown", ui.PromptText.Contains("START"));
            yield return Shot("prompt");
            yield return Press(Pads.P2, GamepadButton.Start);
            yield return Until("player 2 back", () => Player2.Alive, 5);
            yield return new WaitForSecondsRealtime(0.8f);
            Check("prompt gone, prepared for two", ui.PromptText == "" && Prepared == 2);
            yield return Shot("toast");
            yield return DriveBoth("after the menus");
        }


        void Hud1(string when)
        {
            foreach (var type in new[] { typeof(NitroUI), typeof(PlayerStressBarUI), typeof(PlayerStressUI) })
                foreach (Component c in Resources.FindObjectsOfTypeAll(type))
                {
                    if (!c.gameObject.scene.IsValid()) continue;
                    var r = (RectTransform)c.transform; var root = c.GetComponentInParent<Canvas>(true).rootCanvas.transform;
                    string more = "";
                    if (type == typeof(NitroUI)) more = " fills=" + string.Join(",", ((Array)F(c, "nitroBars")).Cast<object>().Select(b => ((UnityEngine.UI.Image)F(b, "fill")).fillAmount.ToString("F2") + (((Component)b).gameObject.activeInHierarchy ? "" : "off")).ToArray());
                    if (type == typeof(PlayerStressBarUI)) more = " fill=" + ((UnityEngine.UI.Image)F(c, "fastFill")).fillAmount.ToString("F2") + " show=" + F(F(c, "easeUI"), "show") + " visible=" + F(F(c, "easeUI"), "visible") + " easeScale=" + ((Component)F(c, "easeUI")).transform.lossyScale.x.ToString("F2") + " bar@" + root.InverseTransformPoint(((Component)F(c, "fastFill")).transform.position);
                    L(when + " " + type.Name + " " + PathOf(c.transform) + (c.gameObject.activeInHierarchy ? "" : " [off]") + " owned2=" + Player2.Owned.Contains(c.GetInstanceID()) + " @" + root.InverseTransformPoint(r.position) + more);
                }
        }

        // Gives each player different stress and turbo charge and records what the displays do.
        static Component Ui(Type t, bool p2) { return (Component)Resources.FindObjectsOfTypeAll(t).Cast<Component>().FirstOrDefault(c => c.gameObject.scene.IsValid() && Player2.Owned.Contains(c.GetInstanceID()) == p2); }
        static float Fill(object o, string f) { return ((UnityEngine.UI.Image)F(o, f)).fillAmount; }
        static float Shown(bool p2, int bar) { return Fill(((Array)F(Ui(typeof(NitroUI), p2), "nitroBars")).GetValue(bar), "fill"); }

        // Where the stress bar is, and where its forklift is on the player's half (0..1 of the screen).
        void Where(string when)
        {
            foreach (bool p2 in new[] { false, true })
            {
                var bar = Ui(typeof(PlayerStressBarUI), p2); var root = (RectTransform)bar.GetComponentInParent<Canvas>().rootCanvas.transform;
                var at = root.InverseTransformPoint(bar.transform.parent.position); var a = new Vector2(at.x / root.rect.width + .5f, at.y / root.rect.height + .5f);
                var cam = Camera.allCameras.First(c => p2 ? c.name == "SplitCrew P2 Camera" : c.name == "prefab-camera");
                var v = cam.WorldToViewportPoint(((Transform)F(Of<PlayerStressVisual>(p2 ? Player2.Go : P1Go), "playerUITransform")).position);
                var want = Plugin.Stacked.Value ? new Vector2(v.x, v.y / 2 + (p2 ? 0 : .5f)) : new Vector2(v.x / 2 + (p2 ? .5f : 0), v.y);
                Check(when + ": P" + (p2 ? 2 : 1) + " stress bar is over their forklift (" + a.ToString("F2") + " want " + want.ToString("F2") + ")", (a - want).magnitude < 0.03f);
            }
        }

        // Really drift one forklift and compare both turbo displays with the real charge every frame.
        static void FakeOil() { var f = AccessTools.Field(typeof(PlayerEffects), "_syncContext"); f.SetValue(Of<PlayerEffects>(Player2.Go), Enum.Parse(f.FieldType, "Oil")); }

        IEnumerator Trigger(string when)
        {
            var d = AggroInputManager.input.Game.Drift; var pad = Pads.P1;
            L(when + " devices=" + (AggroInputManager.input.devices.HasValue ? string.Join(",", AggroInputManager.input.devices.Value.Select(x => x.name).ToArray()) : "all") + " P1=" + pad.name + " mask=" + AggroInputManager.input.bindingMask + " bindings=" + string.Join(" | ", d.bindings.Select(b => b.effectivePath + " {" + b.groups + "} i=" + b.effectiveInteractions + " p=" + b.effectiveProcessors).ToArray()) + " controls=" + string.Join(",", d.controls.Select(x => x.path).ToArray()) + " type=" + d.type);
            foreach (bool viaEvent in new[] { false, true })
            {
                float v = 0, t = 0;
                for (int i = 0; i < 12; i++)
                {
                    if (!viaEvent) InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f });
                    else { UnityEngine.InputSystem.LowLevel.InputEventPtr e; using (UnityEngine.InputSystem.LowLevel.StateEvent.From(pad, out e)) { pad.leftTrigger.WriteValueIntoEvent(1f, e); InputSystem.QueueEvent(e); } }
                    yield return null; v = Math.Max(v, d.ReadValue<float>()); t = Math.Max(t, pad.leftTrigger.ReadValue());
                }
                InputSystem.QueueStateEvent(pad, new GamepadState()); yield return null; yield return null;
                L(when + (viaEvent ? " event" : " state") + ": trigger=" + t + " drift action=" + v + " phase=" + d.phase + " mode=" + AggroInputManager.mode);
            }
        }

        IEnumerator DriftMeter(bool p2)
        {
            var pad = p2 ? Pads.P2 : Pads.P1; string who = p2 ? "P2" : "P1";
            var me = Of<NitroController>(p2 ? Player2.Go : P1Go); var other = Of<NitroController>(p2 ? P1Go : Player2.Go);
            foreach (var n in new[] { me, other }) { n.nitroCharges = 0; n.nitroBuildUpLevel = 0; }
            foreach (var g in new[] { P1Go, Player2.Go }) Of<PlayerStress>(g).RequestClearStress();
            yield return null; yield return null;
            var vc = Of<VehicleController>(p2 ? Player2.Go : P1Go); var rb = vc.GetComponent<Rigidbody>(); float fast = 0, next = 0; var from = rb.position;
            var path = AggroInputManager.input.Game.Drift.bindings.Select(b => b.effectivePath).First(x => x != null && x.StartsWith("<Gamepad>/")).Substring(10);
            var drift = pad.TryGetChildControl(path); L(who + " drift control " + path);
            float top = 0, worst = 0, leak = 0; int gained = 0; bool shot = false; float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 4f)
            {
                float a = (Time.realtimeSinceStartup - t0) * 2.2f; UnityEngine.InputSystem.LowLevel.InputEventPtr e;
                using (UnityEngine.InputSystem.LowLevel.StateEvent.From(pad, out e)) { pad.leftStick.WriteValueIntoEvent(new Vector2(Mathf.Sin(a), Mathf.Cos(a)), e); ((InputControl<float>)drift).WriteValueIntoEvent(1f, e); InputSystem.QueueEvent(e); }
                yield return new WaitForEndOfFrame();
                fast = Math.Max(fast, rb.velocity.magnitude); if (Time.realtimeSinceStartup > next) { next = Time.realtimeSinceStartup + 0.5f; L("  " + who + " at " + rb.position.ToString("F1") + " speed " + rb.velocity.magnitude.ToString("F1") + " drifting=" + vc.drifting + " crashing=" + F(vc, "_crashingOut") + " slip=" + F(vc, "slippingOutSync") + " mode=" + AggroInputManager.mode + " vcInput.drift=" + F(F(vc, "input"), "drift") + " action=" + AggroInputManager.input.Game.Drift.ReadValue<float>() + "/" + AggroInputManager.input.Game.Drift.enabled + " angle=" + Vector3.Angle((Vector3)F(F(vc, "input"), "steering"), vc.transform.forward).ToString("F0") + " need speed>" + F(vc, "minSpeedToDrift") + " drift>" + F(vc, "minDriftInputToDrift") + " angle>" + F(vc, "minDriftSteeringAngleDeg") + " travel=" + F(vc, "travelSign") + " cold=" + F(vc, "coldStorage") + " type=" + F(vc, "_controlType") + " stick=" + pad.leftStick.ReadValue().ToString("F1") + " LT=" + pad.leftTrigger.ReadValue()); }
                int c = me.nitroCharges; gained = Math.Max(gained, c);
                if (c < 3) { top = Math.Max(top, me.nitroBuildUpLevel); worst = Math.Max(worst, Math.Abs(Shown(p2, c) - Mathf.Clamp01(me.nitroBuildUpLevel))); }
                leak = Math.Max(leak, Math.Abs(Shown(!p2, 0) - Mathf.Clamp01(other.nitroBuildUpLevel)));
                if (!shot && (me.nitroBuildUpLevel > 0.5f)) { shot = true; yield return Shot("drift-" + who); }
            }
            InputSystem.QueueStateEvent(pad, new GamepadState()); yield return null;
            L(who + " drift: highest charge " + top.ToString("F2") + " turbos gained " + gained + " worst display error " + worst.ToString("F3"));
            Check(who + " really charged by drifting", top > 0.3f);
            Check(who + " turbo meter follows the charge", worst < 0.06f);
            Check(who + " drifting leaves the other meter alone", leak < 0.06f);
        }

        IEnumerator Meters(string when)
        {
            Of<PlayerStress>(P1Go).RequestBumpStress(); yield return new WaitForSecondsRealtime(0.8f);
            yield return Trigger(when);
            if (when == "solo") { yield return Shot("solo"); yield break; }
            Hud1("joined");
            float one = Fill(Ui(typeof(PlayerStressBarUI), false), "fastFill"), two = Fill(Ui(typeof(PlayerStressBarUI), true), "fastFill");
            for (int i = 0; i < 2; i++) { Of<PlayerStress>(Player2.Go).RequestBumpStress(); yield return new WaitForSecondsRealtime(0.5f); }
            float one2 = Fill(Ui(typeof(PlayerStressBarUI), false), "fastFill"), two2 = Fill(Ui(typeof(PlayerStressBarUI), true), "fastFill");
            L("stress fill P1 " + one + " -> " + one2 + ", P2 " + two + " -> " + two2);
            Check("P2's stress raises P2's bar", two2 > two + 0.05f); Check("and not P1's", one2 < one + 0.01f);
            Check("P2's bar is visible", ((Component)F(Ui(typeof(PlayerStressBarUI), true), "easeUI")).transform.lossyScale.x > 0.5f * ((Component)Ui(typeof(PlayerStressBarUI), true)).transform.parent.lossyScale.x);
            Where("side by side"); yield return Shot("side");
            yield return DriftMeter(true); yield return DriftMeter(false);
            Where("after driving");
            bool was = Plugin.Stacked.Value; Plugin.Stacked.Value = !was; yield return new WaitForSecondsRealtime(0.4f);
            foreach (var g in new[] { P1Go, Player2.Go }) Of<PlayerStress>(g).RequestBumpStress(); yield return new WaitForSecondsRealtime(0.5f);
            Where("top and bottom"); yield return Shot("stacked");
            Plugin.Stacked.Value = was; yield return null; yield return null; Where("side by side again");
            var pre = AccessTools.DeclaredMethod(typeof(HazardIconManagerUI), "OnUpdatePresentationLate"); Plugin.Harmony.Patch(pre, new HarmonyMethod(typeof(SelfTest), "FakeOil"));
            float till = Time.realtimeSinceStartup + 1.2f; bool on2 = false, on1 = false;
            while (Time.realtimeSinceStartup < till)
            {
                yield return new WaitForEndOfFrame();
                foreach (bool p in new[] { false, true }) foreach (var h in ((System.Collections.IEnumerable)F(Ui(typeof(HazardIconManagerUI), p), "hazardIcons"))) if (h.ToString().Contains("oil")) { bool v = ((Component)F(h, "easeUI")).transform.localScale.x > 0.5f; if (p) on2 = v; else on1 = v; }
            }
            yield return Shot("hazard"); Check("P2 in oil shows P2's hazard icon", on2); Check("and not P1's", !on1);
        }

        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(72); Finish("watchdog"); }

        // Without focus the game ignores controllers and clicks, so a failure then says nothing about the mod.
        float _blind, _behind, _clock, _clockFrom;
        void Finish(string why) { float real = Time.realtimeSinceStartup - _clockFrom; L("game clock ran at " + (100 * _clock / real).ToString("F0") + "% of real time" + (_clock / real < .85f ? ": TOO SLOW, failures in this run say nothing about the mod" : "")); L("window without focus for " + _blind.ToString("F1") + "s, not in front for " + _behind.ToString("F1") + "s of " + Time.realtimeSinceStartup.ToString("F0") + "s"); L("DONE (" + why + ") failures=" + _fail); Application.Quit(); }
    }
}
