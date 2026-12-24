// Self-test for three and four players (part F; SPLITCREW_COUNT = 3 or 4, SPLITCREW_MODE = play or speed).
using System;
using System.Collections;
using System.Collections.Generic;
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
        static IEnumerable<int> Playing { get { return Enumerable.Range(0, Crew.Max).Where(s => Crew.IsAlive(s)); } }
        static Component UiOf(Type t, int slot) { return Resources.FindObjectsOfTypeAll(t).Cast<Component>().FirstOrDefault(c => c.gameObject.scene.IsValid() && Crew.SlotOf(c) == slot); }
        static float Input(int slot) { Ctx.Push(slot); try { return AggroInputManager.input.Game.Steering.ReadValue<Vector2>().magnitude; } finally { Ctx.Pop(); } }

        IEnumerator JoinWith(Gamepad pad, int expect)
        {
            yield return Press(pad, GamepadButton.Start);
            yield return Until("player " + (expect + 1), () => Crew.G[expect].Alive, 8);
            Check("that controller now drives player " + (expect + 1), Pads.Of[expect] == pad);
            yield return new WaitForSecondsRealtime(0.4f);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        // Unity believes it has the focus until it loses it, so a window that never came to the front has to be asked for from Windows.
        static bool Front() { uint id; GetWindowThreadProcessId(GetForegroundWindow(), out id); return id == System.Diagnostics.Process.GetCurrentProcess().Id; }

        // Each controller in turn: its own forklift moves, nobody else's gets any input.
        IEnumerator DriveAll(string where)
        {
            foreach (int s in Playing.ToArray())
            {
                var from = Playing.ToDictionary(p => p, p => Crew.Body(p).transform.position); float stray = 0, own = 0, stick = 0, dt = 0; int frames = 0, seen = 0; float sum = 0, raw = 0, t0 = Time.time, u0 = Time.unscaledTime, r0 = Time.realtimeSinceStartup; var car = Of<VehicleController>(Crew.Body(s));
                float end = Time.realtimeSinceStartup + 0.7f; int o = s;
                while (Time.realtimeSinceStartup < end)
                {
                    InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState { leftStick = new Vector2(0, -1) }); yield return null; frames++; dt = Math.Max(dt, Time.unscaledDeltaTime); sum += Time.deltaTime; raw += Time.unscaledDeltaTime; float now = Pads.Of[s].leftStick.ReadValue().magnitude; stick = Math.Max(stick, now); if (now > .5f) seen++;
                    foreach (int p in Playing) if (p != o) stray = Math.Max(stray, Input(p)); else own = Math.Max(own, Input(p));
                }
                InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState());
                float moved = Vector3.Distance(from[s], Crew.Body(s).transform.position);
                L("  real=" + (Time.realtimeSinceStartup - r0).ToString("F2") + " delta=" + sum.ToString("F2") + " time=" + (Time.time - t0).ToString("F2") + " unscaledDelta=" + raw.ToString("F2") + " unscaledTime=" + (Time.unscaledTime - u0).ToString("F2") + " frames=" + frames + " longest=" + (dt * 1000).ToString("F0") + "ms stick=" + stick.ToString("F2") + " in " + seen + " frames, input=" + own.ToString("F2") + " timeScale=" + Time.timeScale + " crash=" + F(car, "_crashingOut") + " kinematic=" + Crew.Body(s).GetComponentInChildren<Rigidbody>().isKinematic + " focus=" + Application.isFocused + " front=" + Front() + " update=" + InputSystem.settings.updateMode + " refresh=" + Screen.currentResolution.refreshRate + " vsync=" + QualitySettings.vSyncCount + "/" + Application.targetFrameRate + " pad=" + Pads.Of[s].name + " on=" + Pads.Of[s].enabled + " all=" + string.Join(",", Gamepad.all.Select(g => g.name + (g.enabled ? "" : "(off)")).ToArray()));
                Check(where + ": controller " + (s + 1) + " drives only player " + (s + 1) + " (moved " + moved.ToString("F1") + ", others' input " + stray.ToString("F2") + ")", moved > 0.3f && own > 0.9f && stray == 0f);
                yield return new WaitForSecondsRealtime(0.25f);
            }
        }

        static Rect Seen(Component c)
        {
            var r = (RectTransform)c.transform; var root = (RectTransform)c.GetComponentInParent<Canvas>().rootCanvas.transform; var w = new Vector3[4]; r.GetWorldCorners(w);
            var p = w.Select(x => { var q = root.InverseTransformPoint(x); return new Vector2(q.x / root.rect.width + .5f, q.y / root.rect.height + .5f); }).ToArray();
            return Rect.MinMaxRect(p.Min(x => x.x), p.Min(x => x.y), p.Max(x => x.x), p.Max(x => x.y));
        }

        IEnumerator Huds(string where)
        {
            foreach (int s in Playing) { var n = Of<NitroController>(Crew.Body(s)); n.nitroCharges = s % 3; n.nitroBuildUpLevel = 0.2f + 0.15f * s; Of<PlayerStress>(Crew.Body(s)).RequestClearStress(); }
            yield return null;
            foreach (int s in Playing) for (int i = 0; i <= s; i++) if (i < 2) Of<PlayerStress>(Crew.Body(s)).RequestBumpStress();
            yield return new WaitForSecondsRealtime(0.5f);
            foreach (int s in Playing) { var n = Of<NitroController>(Crew.Body(s)); n.nitroCharges = s % 3; n.nitroBuildUpLevel = 0.2f + 0.15f * s; }
            yield return new WaitForEndOfFrame(); yield return new WaitForEndOfFrame();
            foreach (int s in Playing)
            {
                string who = where + ": P" + (s + 1); var a = View.Area[s]; var n = Of<NitroController>(Crew.Body(s));
                float shown = Fill(((Array)F(UiOf(typeof(NitroUI), s), "nitroBars")).GetValue(n.nitroCharges), "fill");
                Check(who + " turbo meter shows their charge (" + shown.ToString("F2") + " of " + n.nitroBuildUpLevel.ToString("F2") + ")", Math.Abs(shown - n.nitroBuildUpLevel) < 0.06f);
                var nitro = ((Array)F(UiOf(typeof(NitroUI), s), "nitroBars")).Cast<Component>().Where(b => b.gameObject.activeInHierarchy).Select(b => Seen(b)).ToArray();
                Check(who + " turbo meter is inside their view (" + string.Join(" ", nitro.Select(r => r.ToString("F3")).ToArray()) + ")", nitro.Length > 0 && nitro.All(r => r.xMin > a.xMin - .005f && r.xMax < a.xMax + .005f && r.yMin > a.yMin - .015f && r.yMax < a.yMax + .005f));
                var bar = UiOf(typeof(PlayerStressBarUI), s); var mm = (Vector2)F(bar, "fillbarMinMax");
                float norm = (float)AccessTools.Property(typeof(PlayerStress), "stressNormalizedValue").GetValue(Of<PlayerStress>(Crew.Body(s)), null);
                Check(who + " stress bar shows their stress (" + norm.ToString("F2") + ")", norm > 0 && Math.Abs(Fill(bar, "fastFill") - (mm.x + (mm.y - mm.x) * norm)) < 0.03f);
                var root = (RectTransform)bar.GetComponentInParent<Canvas>().rootCanvas.transform; var q = root.InverseTransformPoint(bar.transform.parent.position);
                var at = new Vector2(q.x / root.rect.width + .5f, q.y / root.rect.height + .5f);
                var v = View.Of(s).WorldToViewportPoint(((Transform)F(Of<PlayerStressVisual>(Crew.Body(s)), "playerUITransform")).position);
                var want = new Vector2(a.x + v.x * a.width, a.y + v.y * a.height);
                Check(who + " stress bar is over their forklift (" + at.ToString("F2") + " want " + want.ToString("F2") + ")", (at - want).magnitude < 0.03f);
            }
            var hints = new[] { typeof(NitroUI), typeof(HazardIconManagerUI), typeof(HotkeyHintsUI), typeof(ShopItemUI) };
            L(where + " copies: " + string.Join(", ", hints.Select(t => t.Name + "=" + string.Join("", Playing.Select(s => UiOf(t, s) != null ? (s + 1).ToString() : "-").ToArray())).ToArray()) + "; labels " + string.Join("/", Playing.Skip(1).Select(s => Floaters.Count(s).ToString()).ToArray()) + "; zoom " + string.Join("/", Playing.Select(s => View.Zoom(s).ToString()).ToArray()));
            // Every label must lie in the view it belongs to.
            foreach (int s in Playing.Skip(1))
            {
                var box = GameObject.Find("ui/game-ui/Canvas"); var a = View.Area[s]; int bad = 0, all = 0;
                foreach (var t in Resources.FindObjectsOfTypeAll<RectTransform>().Where(t => t.gameObject.activeInHierarchy && t.name.EndsWith("(P" + (s + 1) + ")") && t.name.Contains("(Clone)")))
                { all++; var root = (RectTransform)t.GetComponentInParent<Canvas>().rootCanvas.transform; var q = root.InverseTransformPoint(t.position); var p = new Vector2(q.x / root.rect.width + .5f, q.y / root.rect.height + .5f); if (p.x < a.xMin - .001f || p.x > a.xMax + .001f || p.y < a.yMin - .001f || p.y > a.yMax + .001f) bad++; }
                Check(where + ": P" + (s + 1) + "'s " + all + " labels are inside their view", bad == 0 && all > 0);
            }
        }

        // Wide, low views are brought closer, all others are the game's own; and each camera widens only for its own driver.
        IEnumerator Zooms(string where)
        {
            float fov = (float)F(FindObjectOfType<CameraController>(), "fov"); var who = Playing.ToArray();
            float near = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * Mathf.Deg2Rad / 2) * View.Wide); Func<int, float> want = s => View.Area[s].width > View.Area[s].height * 1.5f ? near : fov;
            float settle = Time.realtimeSinceStartup + 6f; yield return new WaitForSecondsRealtime(1f); while (Time.realtimeSinceStartup < settle && who.Any(s => Mathf.Abs(View.Of(s).fieldOfView - want(s)) > .05f)) yield return null;
            Check(where + ": zoom at rest " + string.Join(", ", who.Select(s => "P" + (s + 1) + " " + View.Of(s).fieldOfView.ToString("F2") + "/" + want(s).ToString("F2")).ToArray()), who.All(s => Mathf.Abs(View.Of(s).fieldOfView - want(s)) < .1f && View.Aim(s).fieldOfView == View.Of(s).fieldOfView));
            foreach (int d in who.Take(2))
            {
                // Whoever is boxed in or gets bumped says nothing about the camera, so look at who really moved, and turn the other way if need be.
                float own = 0, others = 0; int drifted = 0, still = 0; string moves = "";
                for (int go = 0; go < 4 && (drifted < 15 || still == 0); go++)
                {
                    float t0 = Time.realtimeSinceStartup; own = others = 0; drifted = 0; var top = who.ToDictionary(s => s, s => 0f); var by = who.ToDictionary(s => s, s => 0f); var from = who.ToDictionary(s => s, s => s == d ? want(s) : View.Of(s).fieldOfView); // the others may still be easing back
                    while (Time.realtimeSinceStartup - t0 < 1.1f)
                    {
                        float a = go * 1.6f + (Time.realtimeSinceStartup - t0) * (go % 2 == 0 ? 2.2f : -2.2f); InputSystem.QueueStateEvent(Pads.Of[d], new GamepadState { leftStick = new Vector2(Mathf.Sin(a), -Mathf.Cos(a)), leftTrigger = 1f }); yield return null;
                        foreach (int s in who) { var v = Of<VehicleController>(Crew.Body(s)); if (s == d && v.drifting) drifted++; top[s] = Math.Max(top[s], v.drifting ? 99 : v.velocitySync.magnitude); by[s] = Math.Max(by[s], View.Of(s).fieldOfView - from[s]); }
                    }
                    InputSystem.QueueStateEvent(Pads.Of[d], new GamepadState()); yield return new WaitForSecondsRealtime(1.3f);
                    own = by[d]; var calm = who.Where(s => s != d && top[s] < 1f).ToArray(); still = calm.Length; others = calm.Length == 0 ? 0 : calm.Max(s => by[s]); moves += " " + drifted + "/" + still;
                }
                Check(where + ": player " + (d + 1) + " drifts: own view widens by " + own.ToString("F2") + ", that of those standing still by " + others.ToString("F2") + " (frames drifted/standing still:" + moves + ")", drifted >= 15 && own > .3f && still > 0 && others < .15f);
            }
        }

        // Z: the zoom of every view, side by side and top and bottom, and one full view again at the end.
        IEnumerator ZoomPart()
        {
            int n = Count; yield return Offline(Pads.P1); yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1f);
            var pads = new List<Gamepad> { Pads.P1, Pads.P2 }; while (pads.Count < n) pads.Add(InputSystem.AddDevice<Gamepad>("TestPad" + (pads.Count + 1))); yield return Frames(2);
            for (int s = 1; s < n; s++) { yield return Press(pads[s], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.4f); }
            yield return ToRun(() => Enumerable.Range(1, n - 1).All(s => Crew.G[s].Alive)); float fov = (float)F(FindObjectOfType<CameraController>(), "fov");
            Plugin.Stacked.Value = true; yield return Zooms("top and bottom"); yield return Shot("stacked");
            Plugin.Stacked.Value = false; yield return Zooms("side by side"); yield return Shot("beside");
            for (int s = n - 1; s > 0; s--) Crew.G[s].Leave(); yield return new WaitForSecondsRealtime(1.5f);
            Check("alone again: the game's own zoom, full screen (" + View.Of(0).fieldOfView.ToString("F2") + ")", Mathf.Abs(View.Of(0).fieldOfView - fov) < .1f && View.Of(0).rect.width == 1f && View.Of(0).rect.height == 1f);
        }

        IEnumerator Four()
        {
            int count = int.Parse(Environment.GetEnvironmentVariable("SPLITCREW_COUNT") ?? "4");
            var pads = new List<Gamepad> { Pads.P1, Pads.P2 };
            while (pads.Count < count) pads.Add(InputSystem.AddDevice<Gamepad>("TestPad" + (pads.Count + 1)));
            yield return null; yield return null;
            Check("each controller has a player: " + string.Join(",", Pads.Of.Select(p => p == null ? "-" : p.name).ToArray()), pads.Select((p, i) => Pads.Of[i] == p).All(x => x));
            // The last controller joins first and becomes player 2; the rest follow.
            var order = new[] { count - 1 }.Concat(Enumerable.Range(1, count - 2)).ToArray();
            for (int i = 0; i < order.Length; i++) yield return JoinWith(pads[order[i]], i + 1);
            Check(count + " players", Playing.Count() == count);
            Check("the shift is prepared for " + count + ", the game counts " + count, Prepared == count && FindObjectOfType<PlayersManager>().playerCount == count);
            var colors = Playing.Select(s => s == 0 ? Palette.P1Index : Crew.Color(s)).ToArray();
            Check("everybody has their own color: " + string.Join(",", colors.Select(c => c.ToString()).ToArray()), colors.Distinct().Count() == count);
            yield return new WaitForSecondsRealtime(0.8f);
            var views = Camera.allCameras.Where(c => c.targetTexture != null).ToArray();
            Check(count + " cameras fill the screen without overlapping", views.Length == count && Math.Abs(views.Sum(c => c.rect.width * c.rect.height) - 1) < .001f && !views.Any(a => views.Any(b => a != b && a.rect.Overlaps(b.rect))));
            if (Environment.GetEnvironmentVariable("SPLITCREW_MODE") == "speed") { yield return Speed(count); yield break; }
            yield return Huds("break room"); yield return Shot("breakroom");
            yield return DriveAll("break room");
            if (count == 3)
            {
                bool was = Plugin.Stacked.Value; Plugin.Stacked.Value = !was; yield return new WaitForSecondsRealtime(0.4f);
                yield return Huds("other split"); yield return Shot("other-split"); Plugin.Stacked.Value = was; yield return null;
            }

            // Dropout and return, then player 2 leaves and comes back while the others play on.
            var pad3 = Pads.Of[2]; InputSystem.RemoveDevice(pad3); yield return null; yield return null;
            Check("player 3's controller drops: they stay, nobody else's changes", Crew.G[2].Alive && Pads.Of[2] == null && Pads.Of[0] == pads[0] && Pads.Of[1] == pads[count - 1]);
            InputSystem.AddDevice(pad3); yield return null; yield return null;
            Check("player 3's controller comes back to them", Pads.Of[2] == pad3);
            float end = Time.realtimeSinceStartup + 1.3f, most = 0, sumU = 0; int held = 0; var pad2 = Pads.Of[1];
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(pad2, new GamepadState().WithButton(GamepadButton.Start).WithButton(GamepadButton.Select)); yield return null; held++; float lh = Crew.G[1].LeaveHeld; sumU += Time.unscaledDeltaTime; most = Math.Max(most, lh); }
            InputSystem.QueueStateEvent(pad2, new GamepadState()); yield return new WaitForSecondsRealtime(0.4f);
            Check("player 2 left, the others are still in (held " + most.ToString("F2") + "s in " + held + " frames of together " + sumU.ToString("F2") + "s, alive=" + Crew.G[1].Alive + " playing=" + Playing.Count() + " prepared=" + Prepared + " views=" + View.Slots.Count + " menu=" + GameMenuUI.isOpen + ")", !Crew.G[1].Alive && Playing.Count() == count - 1 && Prepared == count - 1 && View.Slots.Count == count - 1);
            yield return Huds("without player 2"); yield return Shot("p2-left");
            yield return JoinWith(pad2, 1);

            // A real shift.
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(FindObjectOfType<ShiftManager>(), null);
            yield return Until("fade out", () => !AggroInputManager.input.Game.enabled, 15);
            yield return Until("shift input", () => AggroInputManager.input.Game.enabled, 20);
            yield return new WaitForSecondsRealtime(1f);
            var at = Playing.Select(s => Crew.Body(s).transform.position).ToArray();
            L("positions " + string.Join(" ", at.Select(p => p.ToString("F1")).ToArray()));
            Check("everybody is in the warehouse, each in their own spot", at.All(p => Vector3.Distance(p, at[0]) < 40f) && !at.Any(p => at.Any(q => p != q && Vector3.Distance(p, q) < 1f)) && at.Distinct().Count() == count);
            yield return DriveAll("shift");
            yield return Huds("shift"); yield return Shot("shift");
        }

        IEnumerator Go(int row)
        {
            for (int i = 0; i < 12 && SplitUi.I.Selected != row; i++) { yield return Press(Pads.Of[1], GamepadButton.DpadDown); yield return new WaitForSecondsRealtime(0.15f); }
            Check("reached row " + row, SplitUi.I.Selected == row);
        }

        // Keyboard and three controllers: two join in the lobby, the last one during the run.
        IEnumerator Three()
        {
            var ui = SplitUi.I; var wait = new WaitForSecondsRealtime(0.2f);
            InputSystem.AddDevice<Gamepad>("TestPad3"); yield return null; yield return null;
            yield return Offline(null); yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1.2f);
            Check("keyboard is player 1, the controllers players 2 to 4", Pads.P1 == null && Pads.Of.Skip(1).All(p => p != null));
            for (int s = 1; s < 3; s++) { yield return Press(Pads.Of[s], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.4f); Check("player " + (s + 1) + " parked", Crew.G[s].Parked); }
            yield return Key1(Key.F9); Check("panel open", ui.IsOpen); yield return Shot("panel3");
            yield return Go(3); yield return Press(Pads.Of[1], GamepadButton.DpadRight); yield return wait;
            yield return Go(4); int was = Crew.Color(2), two = Crew.Color(1); yield return Press(Pads.Of[1], GamepadButton.DpadRight); yield return wait;
            Check("player 3's color changed, player 2's did not", Crew.Color(2) != was && Crew.Color(1) == two && Plugin.Colors[2].Value == Crew.Color(2));
            yield return Key1(Key.Escape); yield return new WaitForSecondsRealtime(1f);
            AccessTools.Method(typeof(LobbyManager), "ServerStartContract").Invoke(FindObjectOfType<LobbyManager>(), new object[] { 0 });
            yield return Until("everybody in", () => Crew.AliveCount == 2 && AggroInputManager.input.Game.enabled, 20);
            yield return new WaitForSecondsRealtime(1.2f);
            Check("exactly three players, prepared for three", Playing.SequenceEqual(new[] { 0, 1, 2 }) && Prepared == 3);
            Check("prompt offers the free controller: " + ui.PromptText, ui.PromptText.StartsWith("Player 4"));
            yield return Shot("three");
            var at = Playing.ToDictionary(p => p, p => Crew.Body(p).transform.position);
            float end = Time.realtimeSinceStartup + 0.7f;
            while (Time.realtimeSinceStartup < end) { InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.S)); yield return null; }
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); yield return wait;
            Check("the keyboard drives only player 1", Vector3.Distance(at[0], Crew.Body(0).transform.position) > 0.3f && Input(1) == 0 && Input(2) == 0);
            yield return JoinWith(Pads.Of[3], 3);
            Plugin.P1Keyboard.Value = false; yield return null; yield return null;
            Check("keyboard off with everyone playing: player 1 takes the last controller, 2 and 3 keep theirs", Pads.P1 != null && Pads.Of[1] != null && Pads.Of[2] != null && Pads.Of[3] == null);
            Plugin.P1Keyboard.Value = true; yield return null; yield return null;
            Check("keyboard on again: that controller goes back to player 4", Pads.P1 == null && Pads.Of.Skip(1).All(p => p != null));
        }

        IEnumerator Speed(int count)
        {
            AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext").Invoke(FindObjectOfType<ShiftManager>(), null);
            yield return Until("fade out", () => !AggroInputManager.input.Game.enabled, 15);
            yield return Until("shift input", () => AggroInputManager.input.Game.enabled, 20);
            Screen.SetResolution(1920, 1080, false); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return new WaitForSecondsRealtime(3);
            for (int left = count; left >= 1; left--)
            {
                yield return Measure(left + " players"); 
                if (left > 1) { Crew.G[left - 1].Leave(); yield return new WaitForSecondsRealtime(0.5f); }
            }
        }
    }
}
