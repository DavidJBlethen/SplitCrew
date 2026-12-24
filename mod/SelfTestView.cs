// Self-tests for what each player sees: how evenly things move from picture to picture (part Q), and the shop card (part P).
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
        // Into the break room with everybody.
        IEnumerator IntoRun(int n)
        {
            yield return Offline(Pads.P1); yield return Until("lobby", () => Lobby.Here, 20); yield return new WaitForSecondsRealtime(1f);
            var pads = new List<Gamepad> { Pads.P1, Pads.P2 }; while (pads.Count < n) pads.Add(InputSystem.AddDevice<Gamepad>("TestPad" + (pads.Count + 1))); yield return Frames(2);
            for (int s = 1; s < n; s++) { yield return Press(pads[s], GamepadButton.Start); yield return new WaitForSecondsRealtime(0.4f); }
            yield return ToRun(() => Enumerable.Range(1, n - 1).All(s => Crew.G[s].Alive)); yield return new WaitForSecondsRealtime(1.5f);
        }

        class Track { public List<Vector3> Body = new List<Vector3>(), Eye = new List<Vector3>(), Shape = new List<Vector3>(); }

        float _steps, _kept, _shake;
        // Everybody drives in circles; every picture is noted down.
        IEnumerator Motion(string what, float secs)
        {
            var who = Playing.ToArray(); var tr = who.ToDictionary(s => s, s => new Track()); var real = new List<double>(); var dt = new List<float>();
            var home = who.ToDictionary(s => s, s => Crew.Body(s).transform.position); var shape = who.ToDictionary(s => s, s => Crew.Body(s).GetComponentsInChildren<Renderer>().First(r => r.name == "m-forklift").transform);
            foreach (int s in who) { var rb = Crew.Body(s).GetComponent<Rigidbody>(); L(what + ": P" + (s + 1) + " smoothing=" + rb.interpolation + " kinematic=" + rb.isKinematic + " nested=" + shape[s].IsChildOf(Crew.Body(s).transform)); }
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < secs)
            {
                float t = Time.realtimeSinceStartup - t0;
                foreach (int s in who) { float a = t * 1.9f + s * 1.6f; InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState { leftStick = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) }); }
                yield return new WaitForEndOfFrame();
                if (t > .8f) { real.Add(Time.realtimeSinceStartupAsDouble); dt.Add(Time.deltaTime); foreach (int s in who) { tr[s].Body.Add(Crew.Body(s).transform.position); tr[s].Eye.Add(View.Of(s).transform.position); tr[s].Shape.Add(shape[s].position); } }
                yield return null;
            }
            foreach (int s in who) InputSystem.QueueStateEvent(Pads.Of[s], new GamepadState());
            var gap = Enumerable.Range(1, real.Count - 1).Select(i => (float)((real[i] - real[i - 1]) * 1000)).ToList(); var sorted = gap.OrderBy(x => x).ToList(); float mid = sorted[sorted.Count / 2];
            L(what + ": pictures " + (1000 / gap.Average()).ToString("F0") + "/s, median " + mid.ToString("F2") + "ms, 5%..95% " + sorted[sorted.Count / 20].ToString("F2") + ".." + sorted[sorted.Count * 19 / 20].ToString("F2") + ", longest " + sorted.Last().ToString("F1") + ", uneven steps " + (100f * Enumerable.Range(1, gap.Count - 1).Count(i => Mathf.Abs(gap[i] - gap[i - 1]) > mid * .3f) / gap.Count).ToString("F0") + "%, game clock steps change by " + (100 * Enumerable.Range(1, dt.Count - 1).Average(i => Mathf.Abs(dt[i] - dt[i - 1])) / dt.Average()).ToString("F1") + "% (" + (dt.Skip(1).Sum() / (real.Last() - real[0]) * 100).ToString("F1") + "% of real time), engine step off by " + Enumerable.Range(1, gap.Count - 1).Average(i => Mathf.Abs(dt[i] * 1000 - gap[i - 1])).ToString("F2") + "ms, vsync " + QualitySettings.vSyncCount + "/" + Application.targetFrameRate + " " + Screen.width + "x" + Screen.height + "@" + Screen.currentResolution.refreshRate);
            L(what + ": histogram " + string.Join(" ", gap.GroupBy(g => Mathf.Round(g * 1.2f / 5f * 5f) / 1.2f).OrderBy(g => g.Key).Where(g => g.Count() > gap.Count / 100).Select(g => g.Key.ToString("F1") + "ms:" + (100 * g.Count() / gap.Count) + "%").ToArray()));
            _steps = 100 * Enumerable.Range(1, dt.Count - 1).Average(i => Mathf.Abs(dt[i] - dt[i - 1])) / dt.Average(); _kept = (float)(dt.Skip(1).Sum() / (real.Last() - real[0]) * 100); _shake = 0;
            foreach (int s in who)
            {
                Func<List<Vector3>, string> rate = p => { float still = 0, moving = 0, rough = 0, sum = 0; float last = -1; for (int i = 1; i < p.Count; i++) { float v = (p[i] - p[i - 1]).magnitude / dt[i]; if (last > 2f) { moving++; if (v < .05f * last) still++; rough += Mathf.Abs(v - last); sum += last; } if (v > 0 || last < 0) last = v; } return moving < 20 ? "hardly moved" : "stood still in " + (100 * still / moving).ToString("F0") + "% of " + moving + " pictures, speed changes " + (100 * rough / sum).ToString("F1") + "% per picture"; };
                var rel = Enumerable.Range(0, tr[s].Body.Count).Select(i => tr[s].Body[i] - tr[s].Eye[i]).ToList(); float shake = Enumerable.Range(1, rel.Count - 2).Average(i => (rel[i + 1] - 2 * rel[i] + rel[i - 1]).magnitude); _shake += shake * 1000 / who.Length;
                L(what + ": P" + (s + 1) + " forklift " + rate(tr[s].Body) + "; shape " + rate(tr[s].Shape) + "; camera " + rate(tr[s].Eye) + "; shakes in the picture by " + (shake * 1000).ToString("F2") + " mm");
            }
        }

        IEnumerator MotionPart()
        {
            int n = Count; if (Env("SPLITCREW_FULL", 0) == 0) Screen.SetResolution(1920, 1080, false); yield return IntoRun(n);
            Plugin.Stacked.Value = true; Plugin.Steady.Value = false; yield return new WaitForSecondsRealtime(.5f); int own = QualitySettings.vSyncCount; yield return Motion("before", 5f); float shook = _shake, uneven = _steps;
            Plugin.Steady.Value = true; yield return new WaitForSecondsRealtime(6.5f); L("pace found: every " + Pace.Every + " refreshes"); yield return Motion("steady", 6f);
            if (Pace.Every > 0) { Check("the game clock moves evenly: steps change by " + _steps.ToString("F1") + "% instead of " + uneven.ToString("F1") + "%", _steps < 8 && _steps < uneven); Check("it keeps to real time: " + _kept.ToString("F1") + "%", _kept > 98 && _kept < 102); Check("less shaking: " + _shake.ToString("F1") + " mm instead of " + shook.ToString("F1"), _shake < shook); } else L("this computer is too slow for a steady pace");
            // Other picture rates to compare: SPLITCREW_SYNC="vsync:frames,..."
            var modes = (Environment.GetEnvironmentVariable("SPLITCREW_SYNC") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); int v0 = QualitySettings.vSyncCount, f0 = Application.targetFrameRate;
            foreach (var m in modes) { var p = m.Split(':'); QualitySettings.vSyncCount = int.Parse(p[0]); Application.targetFrameRate = int.Parse(p[1]); yield return new WaitForSecondsRealtime(.6f); yield return Motion("beside with " + m, 4f); }
            QualitySettings.vSyncCount = v0; Application.targetFrameRate = f0; yield return new WaitForSecondsRealtime(.4f);
            for (int s = n - 1; s > 0; s--) Crew.G[s].Leave(); yield return new WaitForSecondsRealtime(1f); Check("alone: the game's own picture rate again", Pace.Every == 0 && QualitySettings.vSyncCount == own && Time.captureDeltaTime == 0); yield return Motion("alone", 4f);
        }

        void Tree(Transform t, int deep, int max)
        {
            var r = t as RectTransform; L(new string(' ', deep * 2) + t.name + (t.gameObject.activeSelf ? "" : " (off)") + (r == null ? "" : " pos=" + r.localPosition.ToString("F0") + " size=" + r.rect.size.ToString("F0") + " pivot=" + r.pivot + " anchors=" + r.anchorMin + r.anchorMax + " scale=" + r.localScale.x.ToString("F2") + " turn=" + r.localEulerAngles.z.ToString("F0")) + " [" + string.Join(",", t.GetComponents<Component>().Where(c => c != null && !(c is Transform) && !(c is CanvasRenderer)).Select(c => c.GetType().Name).ToArray()) + "]");
            if (deep < max) foreach (Transform c in t) Tree(c, deep + 1, max);
        }

        // Puts a player in front of a shop station so that its card opens. Player 1 is slot 0.
        IEnumerator AtShop(int slot, ShopHolder h)
        {
            var at = h.trigger.bounds.center; at.y = 0;
            for (int i = 0; i < 8; i++)
            {
                var from = Quaternion.Euler(0, 45 * i, 0) * Vector3.right; var pos = at + from * 3f; if (Physics.CheckBox(pos + Vector3.up * 1.5f, new Vector3(1.1f, .9f, 1.1f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                Crew.Body(slot).GetComponent<NetworkTransformBase>().ServerTeleport(pos, Quaternion.LookRotation(-from)); View.Snap(slot); yield return new WaitForSecondsRealtime(.35f);
                ShopHolder got; if (Of<PlayerGrabber>(Crew.Body(slot)).TryGetShopHolderGrabTarget(out got) && got == h) { L("P" + (slot + 1) + " stands at " + h.name + ", side " + i); yield break; }
            }
            L("P" + (slot + 1) + " found no way to " + h.name);
        }

        static ShopPanelUI CardOf(int slot, ShopPanelUI first) { return slot == 0 ? first : Hud.Card(slot); }
        static T Ask<T>(int slot, Func<T> what) { if (slot > 0) Ctx.Push(slot); try { return what(); } finally { if (slot > 0) Ctx.Pop(); } }
        static ShopItemObject Item(ShopHolder h) { ShopItemObject o; h.TryGetShopItem(out o); return o; }
        // The paper and the price bubble, as a part of the screen.
        static Rect OnScreen(ShopPanelUI card)
        {
            var root = (RectTransform)card.GetComponentInParent<Canvas>().rootCanvas.transform; float x0 = 9, x1 = -9, y0 = 9, y1 = -9; var c = new Vector3[4];
            foreach (var t in new[] { "clipBoard", "BuyText" }) { ((RectTransform)card.GetComponentsInChildren<Transform>(true).First(x => x.name == t)).GetWorldCorners(c); foreach (var w in c) { var p = Vector2.Scale((Vector2)root.InverseTransformPoint(w) - root.rect.min, new Vector2(1 / root.rect.width, 1 / root.rect.height)); x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y); } }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        IEnumerator ShopPart()
        {
            int n = Count; yield return IntoRun(n); var panel = AggroManagerBase<ShopPanelUI>.instance; L("path " + PathOf(panel.transform)); foreach (var f in new[] { "hideOffset", "animationTime" }) L(f + "=" + F(panel, f));
            var shops = FindObjectsOfType<ShopHolder>().Where(h => { ShopItemObject o; return h.TryGetShopItem(out o); }).ToArray(); L("stations: " + shops.Length);
            L("cards: " + FindObjectsOfType<ShopPanelUI>().Length); Check("the game still knows its own card", AggroManagerBase<ShopPanelUI>.instance == panel && Crew.SlotOf(panel) == 0);
            foreach (bool stacked in new[] { false, true })
            {
                string how = stacked ? "stacked" : "beside"; Plugin.Stacked.Value = stacked; yield return new WaitForSecondsRealtime(.4f);
                for (int s = 0; s < n; s++) yield return AtShop(s, shops[s]);
                yield return new WaitForSecondsRealtime(.8f); yield return Shot("shop-" + how);
                for (int s = 0; s < n; s++)
                {
                    var card = CardOf(s, panel); ShopItemObject o; shops[s].TryGetShopItem(out o); var d = (ShopPanelUI.Data)F(card, "currentData"); var r = OnScreen(card); var a = View.Area[s];
                    var nd = (ShopPanelUI.Data)F(card, "nextData"); ShopHolder now; Of<PlayerGrabber>(Crew.Body(s)).TryGetShopHolderGrabTarget(out now); L("player " + (s + 1) + " at " + now + ", wants " + shops[s] + ", card shows " + d.holder + ", next " + nd.holder + ", visible " + F(card, "isVisible") + ", sliding " + F(card, "isTransitioning") + ", same " + (d.holder == shops[s]) + (d.itemIcon == o.icon));
                    Check(how + ": player " + (s + 1) + " has a card of their own station", (bool)F(card, "isVisible") && d.holder == shops[s] && d.itemIcon == o.icon);
                    Check(how + ": card of player " + (s + 1) + " " + r + " is inside view " + a, r.width > .1f && r.xMin > a.xMin - .035f && r.xMax < a.xMax && r.yMin > a.yMin - .01f && r.yMax < a.yMax + .01f);
                    Check(how + ": it leaves the room's title free", r.xMax < .385f || r.xMin > .615f || r.yMax < .915f);
                    Check(how + ": it leaves the middle of the view free", r.xMax < a.center.x + .01f * a.width);
                    bool can = Ask(s, () => shops[s].LocalPlayerCanPurchase()); Check(how + ": buy hint of player " + (s + 1) + " fits (" + can + ")", ((GameObject)F(card, "buyHintGameObject")).activeSelf == can);
                }
                // Everybody drives off: no card may cross somebody else's view on its way out, and all end up outside the screen.
                float crossed = 0, across = 0, t0 = Time.realtimeSinceStartup;
                for (int s = 0; s < n; s++) Crew.Body(s).GetComponent<NetworkTransformBase>().ServerTeleport(Crew.Body(s).transform.position + new Vector3(0, 0, -9f - 2.5f * s), Crew.Body(s).transform.rotation);
                while (Time.realtimeSinceStartup - t0 < 1.2f) { yield return new WaitForEndOfFrame(); for (int s = 0; s < n; s++) { var r = OnScreen(CardOf(s, panel)); foreach (int o in View.Slots) if (o != s) { var a = View.Area[o]; float dx = Mathf.Min(r.xMax, a.xMax) - Mathf.Max(r.xMin, a.xMin), dy = Mathf.Min(r.yMax, a.yMax) - Mathf.Max(r.yMin, a.yMin); if (dx > .1f) crossed = Mathf.Max(crossed, dy); if (dy > .1f) across = Mathf.Max(across, dx); } } yield return null; }
                Check(how + ": no card crossed another view (up or down " + (crossed * 100).ToString("F1") + "%, sideways " + (across * 100).ToString("F1") + "% of the screen; a tilted paper has empty corners)", crossed < .02f && across < .035f);
                for (int s = 0; s < n; s++) { var r = OnScreen(CardOf(s, panel)); Check(how + ": card of player " + (s + 1) + " is gone " + r, !(bool)F(CardOf(s, panel), "isVisible") && (r.yMin > 1 || r.yMax < 0)); }
            }
            // Two at the same station: the game only ever asked the nearer one.
            yield return AtShop(0, shops[0]); yield return AtShop(1, shops[0]); yield return new WaitForSecondsRealtime(.6f); yield return Shot("same-station");
            ShopHolder g0, g1; bool both = Of<PlayerGrabber>(P1Go).TryGetShopHolderGrabTarget(out g0) & Of<PlayerGrabber>(Player2.Go).TryGetShopHolderGrabTarget(out g1);
            if (both && g0 == g1) Check("two at one station both see it", (bool)F(CardOf(0, panel), "isVisible") && (bool)F(CardOf(1, panel), "isVisible") && ((ShopPanelUI.Data)F(CardOf(1, panel), "currentData")).holder == shops[0]); else L("no room for two at one station");
            // Player 2 buys something with their own button.
            var cheap = shops.Where(h => h != shops[0] && Ask(1, () => h.LocalPlayerCanPurchase()) && (int)AccessTools.Method(typeof(ShopHolder), "GetCost").Invoke(h, new object[] { Item(h).cost }) <= NetworkAggroManagerBase<ShiftManager>.instance.GetMoney()).ToArray(); L("can buy at " + cheap.Length);
            if (cheap.Length > 0)
            {
                yield return AtShop(1, cheap[0]); yield return new WaitForSecondsRealtime(.6f); int had = NetworkAggroManagerBase<ShiftManager>.instance.GetMoney(); var card = CardOf(1, panel);
                yield return Tap(Pads.Input(1).Game.GrabRelease.controls.First(q => q.device == Pads.Of[1])); yield return new WaitForSecondsRealtime(.8f); int now = NetworkAggroManagerBase<ShiftManager>.instance.GetMoney(); yield return Shot("bought");
                Check("player 2 bought it: $" + had + " -> $" + now, now < had); Check("and their card says so", !((GameObject)F(card, "buyHintGameObject")).activeSelf || !(bool)F(card, "isVisible"));
            }
            for (int s = n - 1; s > 0; s--) Crew.G[s].Leave(); yield return new WaitForSecondsRealtime(1f); yield return AtShop(0, shops[0]); yield return new WaitForSecondsRealtime(.6f); yield return Shot("alone");
            var all = OnScreen(panel); Check("alone: the game's card at its full size again " + all, (bool)F(panel, "isVisible") && all.height > .8f && FindObjectsOfType<ShopPanelUI>().Length == 1 && AggroManagerBase<ShopPanelUI>.instance == panel && (float)F(panel, "hideOffset") == -1200f);
        }

    }
}
