// Stages scenes for the pictures on the download page (part G; SPLITCREW_COUNT = 2, 3 or 4, SPLITCREW_CONTRACT = which contract).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aggro.Core;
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
        // The pictures are public, so player 1's Steam name stays out of them.
        static void NoSteamName(ref string __result) { __result = "Player 1"; }
        static void HideNames() { Plugin.Harmony.Patch(AccessTools.Method(typeof(Platform), "GetUserName"), null, new HarmonyMethod(typeof(SelfTest), "NoSteamName")); }
        static int Env(string n, int d) { int v; return int.TryParse(Environment.GetEnvironmentVariable(n) ?? "", out v) ? v : d; }

        // The floor you can drive on reaches further than the floor you can see.
        static Camera _probe; static Texture2D _pix;
        static bool Lit(Vector3 at)
        {
            if (_probe == null) { _probe = new GameObject("Probe").AddComponent<Camera>(); _probe.enabled = false; _probe.orthographic = true; _probe.orthographicSize = 3f; _probe.clearFlags = CameraClearFlags.SolidColor; _probe.backgroundColor = Color.black; _probe.nearClipPlane = .1f; _probe.farClipPlane = 6f; _probe.targetTexture = new RenderTexture(16, 16, 16); _pix = new Texture2D(16, 16, TextureFormat.RGB24, false); }
            _probe.transform.position = at + Vector3.up * 4f; _probe.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); _probe.Render();
            var was = RenderTexture.active; RenderTexture.active = _probe.targetTexture; _pix.ReadPixels(new UnityEngine.Rect(0, 0, 16, 16), 0, 0); RenderTexture.active = was;
            return _pix.GetPixels().Count(q => q.maxColorComponent < .12f) < 13;
        }

        // Every character by themselves on a see-through background: once on black and once on white, the difference is what shows through.
        IEnumerator Portraits(int n)
        {
            const int size = 1024; var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 }; var cam = new GameObject("Portrait").AddComponent<Camera>(); cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.fieldOfView = 16f; cam.targetTexture = rt; cam.nearClipPlane = .5f; cam.farClipPlane = 60f;
            var eye = GameUtil.mainCamera.transform;
            for (int s = 0; s < n; s++)
            {
                var shape = s == 0 ? P1Go : Crew.G[s].Shape; var mine = shape.GetComponentsInChildren<Renderer>().Where(x => x.enabled && !(x is ParticleSystemRenderer) && !(x is TrailRenderer)).ToArray(); var box = mine[0].bounds; foreach (var x in mine) box.Encapsulate(x.bounds); L("portrait " + (s + 1) + ": " + mine.Length + " parts, " + box.size + " " + string.Join(" ", mine.Select(x => x.name).ToArray()));
                yield return new WaitForEndOfFrame();
                var rest = FindObjectsOfType<Renderer>().Where(x => x.enabled && !mine.Contains(x)).ToArray(); foreach (var x in rest) x.enabled = false;
                for (int v = 0; v < 4; v++)
                {
                    var flat = shape.transform.forward; flat.y = 0; var dir = Quaternion.Euler(0, new[] { 0f, 28f, -28f, 180f }[v], 0) * flat.normalized + Vector3.up * .32f; if (v == 3) { dir = (eye.position - box.center).normalized; }
                    cam.transform.position = box.center + dir.normalized * 15f; cam.transform.LookAt(box.center); var shot = new Color[2][];
                    for (int b = 0; b < 2; b++) { cam.backgroundColor = b == 0 ? Color.black : Color.white; cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(size, size, TextureFormat.RGB24, false); tex.ReadPixels(new UnityEngine.Rect(0, 0, size, size), 0, 0); RenderTexture.active = was; shot[b] = tex.GetPixels(); Destroy(tex); }
                    var o = new Texture2D(size, size, TextureFormat.RGBA32, false); var px = new Color[size * size];
                    for (int i = 0; i < px.Length; i++) { var k = shot[0][i]; var w = shot[1][i]; float a = Mathf.Clamp01(1 - Mathf.Max(w.r - k.r, Mathf.Max(w.g - k.g, w.b - k.b))); px[i] = a < .02f ? Color.clear : new Color(k.r / a, k.g / a, k.b / a, a); }
                    o.SetPixels(px); System.IO.File.WriteAllBytes(System.IO.Path.Combine(_dir, "portrait-" + (s + 1) + "-" + v + ".png"), ImageConversion.EncodeToPNG(o)); Destroy(o);
                }
                foreach (var x in rest) if (x != null) x.enabled = true;
            }
        }

        IEnumerator Gallery()
        {
            int n = Count, contract = Env("SPLITCREW_CONTRACT", 0); var w = new WaitForSecondsRealtime(0.2f); Plugin.Stacked.Value = Env("SPLITCREW_STACKED", 0) == 1;
            foreach (var g in Crew.Guests) { Plugin.Hats[g.Slot].Value = ""; Plugin.Names[g.Slot].Value = ""; Plugin.Colors[g.Slot].Value = -1; }
            yield return Offline(Pads.P1); yield return Until("lobby", () => Lobby.Here, 30); yield return new WaitForSecondsRealtime(1f);
            UnlockHats(40);
            var all = (System.Collections.IList)F(Lm, "_allContracts"); for (int i = 0; i < all.Count; i++) L("contract " + i + ": " + all[i]);
            var pads = new List<Gamepad> { Pads.P1, Pads.P2 }; while (pads.Count < n) pads.Add(InputSystem.AddDevice<Gamepad>("TestPad" + (pads.Count + 1))); yield return Frames(2);
            for (int s = 1; s < n; s++) { yield return Press(pads[s], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.3f); }
            int[] hats = { 0, 5, 9, 14 };
            for (int s = 1; s < n; s++) { for (int i = 0; i < hats[s]; i++) yield return Press(pads[s], GamepadButton.DpadRight); L("hat of " + (s + 1) + ": " + Hats.Label(Crew.G[s])); }
            Focus = FindObjectOfType<CostumeChangeUI>().gameObject; yield return w; for (int i = 0; i < 2; i++) { yield return Tap(AggroInputManager.input.Lobby.ChooseRight.controls.First(q => q.device == Pads.P1)); yield return w; }
            Focus = Lm.firstSelectedButton; yield return new WaitForSecondsRealtime(2.6f); if (Env("SPLITCREW_PORTRAITS", 0) == 1) { yield return Portraits(n); yield break; } yield return Shot("lobby");
            if (n > 2) { yield return Press(pads[2], GamepadButton.South); yield return new WaitForSecondsRealtime(0.5f); yield return Shot("lobby-one-ready"); }

            AccessTools.Method(typeof(LobbyManager), "ServerStartContract").Invoke(FindObjectOfType<LobbyManager>(), new object[] { contract });
            yield return Until("everybody in the run", () => Crew.CanSpawn() && Crew.AliveCount == n - 1 && AggroInputManager.input.Game.enabled, 30); yield return new WaitForSecondsRealtime(1f); yield return Shot("breakroom");
            var sm = FindObjectOfType<ShiftManager>(); var next = AccessTools.Method(typeof(ShiftManager), "CmdShiftDevCmdNext"); next.Invoke(sm, null);
            yield return Until("shift input", () => !sm.isTransitioning && sm.GetShiftPhase().ToString() != "BreakRoom" && AggroInputManager.input.Game.enabled, 25); yield return new WaitForSecondsRealtime(0.5f);
            next.Invoke(sm, null); yield return Until("shift phase", () => sm.GetShiftPhase().ToString() == "Shift", 10); yield return new WaitForSecondsRealtime(1f); yield return Shot("shift-start");

            yield return new WaitForSecondsRealtime(3.2f);
            // Open floor inside the warehouse, seen freely by that player's camera, as far apart as possible.
            var who = Playing.ToArray(); var home = new Dictionary<int, Vector3>(); var c = Vector3.zero; foreach (int s in who) c += Crew.Body(s).transform.position / who.Length;
            RaycastHit under; Physics.Raycast(c + Vector3.up * 1.5f, Vector3.down, out under, 5f, ~0, QueryTriggerInteraction.Ignore); L("centre " + c + ", floor " + (under.collider == null ? "none" : under.collider.name));
            var back = View.Of(0).transform.position - Crew.Body(0).transform.position; var open = new List<Vector3>();
            for (int x = -26; x <= 26; x += 2) for (int z = -26; z <= 26; z += 2)
            {
                var at = c + new Vector3(x, 0, z); at.y = 0; RaycastHit h;
                if (!Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out h, 2f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(h.point.y) > .15f || (under.collider != null && h.collider.transform.root != under.collider.transform.root)) continue;
                if (Physics.CheckBox(at + Vector3.up * 1.4f, new Vector3(3f, 1f, 3f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(at + Vector3.up, back.normalized, back.magnitude, ~0, QueryTriggerInteraction.Ignore)) continue;
                open.Add(at);
            }
            open = open.Where(Lit).ToList();
            L("open spots: " + open.Count + " camera offset " + back);
            foreach (int s in who) { var pick = home.Count == 0 ? open.OrderBy(o => (o - c).sqrMagnitude).Cast<Vector3?>().FirstOrDefault() : open.Where(o => home.Values.All(q => Vector3.Distance(o, q) > 5f)).OrderByDescending(o => Math.Min(14f, home.Values.Min(q => Vector3.Distance(o, q))) - .25f * Vector3.Distance(o, c)).Cast<Vector3?>().FirstOrDefault(); home[s] = pick ?? Crew.Body(s).transform.position; L("P" + (s + 1) + " at " + home[s]); }
            var names = ((System.Collections.IEnumerable)Resources.FindObjectsOfTypeAll<Grabbable>()).Cast<Grabbable>().Where(g => !g.gameObject.scene.IsValid()).Select(g => g.gameObject).GroupBy(g => g.name).Select(g => g.First()).ToArray(); L("prefabs: " + string.Join(" ", names.Select(g => g.name).ToArray()));
            var want = new[] { "box-cherry", "box-kiwi", "box-blueberry", "box-watermelon", "box-pineapple", "box-chicken", "box-egg" }; var boxes = want.Select(x => names.FirstOrDefault(g => g.name == x)).Where(g => g != null).ToArray(); if (boxes.Length == 0) boxes = names.Where(g => g.name.StartsWith("box-") && !g.name.Contains("cone")).Take(4).ToArray();
            var yaw = Quaternion.Euler(0, 150, 0);
            foreach (int s in who)
            {
                Crew.Body(s).GetComponent<NetworkTransformBase>().ServerTeleport(home[s], yaw * Quaternion.Euler(0, 40 * s, 0));
                if (boxes.Length > 0) for (int k = 0; k < (s % 2 == 0 ? 2 : 1); k++) { var b = Instantiate(boxes[(s + k) % boxes.Length], home[s] + yaw * Quaternion.Euler(0, 40 * s, 0) * Vector3.forward * 2.2f + Vector3.up * (.05f + 1.3f * k), yaw * Quaternion.Euler(0, 40 * s, 0)); NetworkServer.Spawn(b); }
            }
            yield return new WaitForSecondsRealtime(1.4f); yield return Shot("boxes");
            foreach (int s in who) { int o = s; yield return Tap(o == 0 ? AggroInputManager.input.Game.GrabRelease.controls.First(q => q.device == Pads.P1) : Pads.Input(o).Game.GrabRelease.controls.First(q => q.device == Pads.Of[o])); }
            yield return new WaitForSecondsRealtime(0.7f); yield return Shot("lifted");
            if (Plugin.Stacked.Value) { float was = View.Wide; foreach (float z in new[] { 1f, .8f, .7f, .62f, .55f, .5f }) { View.Wide = z; yield return Frames(3); yield return Shot("boxes-zoom" + (int)(z * 100)); } View.Wide = was; }
            foreach (int s in who) { var nc = Of<NitroController>(Crew.Body(s)); nc.nitroCharges = (s + 1) % 3; nc.nitroBuildUpLevel = .3f; }

            // Round and round their own spot; some drift, some use a turbo.
            float t0 = Time.realtimeSinceStartup, shot = t0 + 0.8f, dropped = 0;
            while (Time.realtimeSinceStartup - t0 < 15f)
            {
                float t = Time.realtimeSinceStartup - t0;
                if (dropped == 0 && t > 6f) { dropped = 1; foreach (int s in who) if (s % 2 == 1) Of<PlayerGrabber>(Crew.Body(s)).RequestPlayerDropBoxes(false, false, false); }
                foreach (int s in who)
                {
                    var body = Crew.Body(s).transform; var d = body.position - home[s]; d.y = 0; float turn = s % 2 == 0 ? 1f : -1f; var side = d.magnitude < .3f ? body.forward : Vector3.Cross(Vector3.up, d.normalized) * turn;
                    var go = side + -d.normalized * Mathf.Clamp((d.magnitude - 2.2f) * .8f, -.6f, 2f); go = Quaternion.Inverse(Quaternion.Euler(0, View.Of(s).transform.eulerAngles.y, 0)) * go.normalized;
                    var st = new GamepadState { leftStick = new Vector2(go.x, go.z), leftTrigger = s % 2 == 1 && t % 4f < 3.2f ? 1f : 0f };
                    if (t % 5f > 3f + s * .4f && t % 5f < 3.25f + s * .4f) st = st.WithButton(GamepadButton.South); InputSystem.QueueStateEvent(Pads.Of[s], st);
                }
                if (Time.realtimeSinceStartup > shot) { shot = Time.realtimeSinceStartup + 0.6f; yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_dir, (++_shot).ToString("00") + "-action.png")); }
                yield return null;
            }
            foreach (int s in who) InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState());
        }
    }
}
