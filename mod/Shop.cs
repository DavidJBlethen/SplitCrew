// The shop card. The game has a single one, made for a whole screen; here every player gets their own, in their own view.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Aggro.Core;
using HarmonyLib;
using UnityEngine;

namespace SplitCrew
{
    static class ShopCards
    {
        static Action<ShopHolder> _look;
        static Action<ShopPanelUI> _use;
        static bool _again;
        // Slides of the copies. The game only runs those of things it registered itself.
        static readonly Dictionary<ShopPanelUI, IEnumerator> _slides = new Dictionary<ShopPanelUI, IEnumerator>();

        public static void Apply()
        {
            var look = CorePatches.Must(typeof(ShopHolder), "OnUpdatePresentationEarly");
            _look = AccessTools.MethodDelegate<Action<ShopHolder>>(look);
            Plugin.Harmony.Patch(look, new HarmonyMethod(typeof(ShopCards), "Everybody"));
            _use = AccessTools.MethodDelegate<Action<ShopPanelUI>>(AccessTools.PropertySetter(typeof(AggroManagerBase<ShopPanelUI>), "instance"));
            Plugin.Harmony.Patch(CorePatches.Must(typeof(EntityBehaviourBase), "StartPresentationCoroutine"), new HarmonyMethod(typeof(ShopCards), "Slide"));
        }

        // Each station asks "is the local player in front of me?" and then fills in "the" card. That is done for everybody,
        // each time with that player's own card in its place.
        static void Everybody(ShopHolder __instance)
        {
            if (_again || !Crew.AnyAlive) return;
            var first = AggroManagerBase<ShopPanelUI>.instance;
            foreach (var g in Crew.Guests)
            {
                var card = g.Alive ? Hud.Card(g.Slot) : null; if (card == null) continue;
                _again = true; Ctx.Push(g.Slot); _use(card);
                try { _look(__instance); } finally { _use(first); Ctx.Pop(); _again = false; }
            }
        }

        static bool Slide(EntityBehaviourBase __instance, IEnumerator __0)
        {
            var card = __instance as ShopPanelUI;
            if (card == null || Crew.SlotOf(card) == 0) return true;
            // Like the game's own: the first step happens at once.
            if (__0.MoveNext()) _slides[card] = __0; else _slides.Remove(card);
            return false;
        }

        // Runs every frame before the copies' own updates.
        public static void Tick()
        {
            if (_slides.Count == 0) return;
            foreach (var s in _slides.ToArray()) if (s.Key == null || !s.Value.MoveNext()) _slides.Remove(s.Key);
        }

        // Scaled down to the view, at its left edge as on a whole screen. While away, a card waits beyond the edge of the
        // screen that its view touches, so that it never slides through somebody else's view.
        public static void Place(ShopPanelUI card, RectTransform t, Vector3 size, Vector3 home, float hide, RectTransform root, Rect a)
        {
            t.localPosition = home; t.localScale = size;
            // The room's title hangs in the middle of the screen's top edge, so a card right next to that stays lower and smaller.
            bool title = a.height < 1 && a.yMax > .99f && a.x > .3f; float k = Mathf.Min(a.width, a.height) * (title ? .8f : 1), y = title ? a.y + k / 2 : a.center.y; Vector2 full = root.rect.size, mid = root.rect.center, at = (Vector2)root.InverseTransformPoint(t.position) - mid;
            t.localScale = size * k;
            Vector3 by = new Vector2((a.x - .5f + k / 2) * full.x, (y - .5f) * full.y) + at * k - at;
            t.localPosition += t.parent.InverseTransformVector(root.TransformVector(by));
            bool up = a.height < 1 && a.yMax > .99f; float far = Mathf.Max(Mathf.Abs(hide), (up ? a.yMax - y : y - a.y) * full.y / k + 600);
            Hide(card, up ? far : -far);
        }

        // The card swings a little past its place on the way. In a low view that would reach into the one next to it.
        public static void Hold(ShopPanelUI card)
        {
            float hide = (float)Hud.Get(card, "hideOffset"); var c = ((RectTransform)Hud.Get(card, "container")).transform; var p = c.localPosition;
            if (p.y * hide < 0) c.localPosition = new Vector3(p.x, 0, p.z);
        }

        // Where the card waits while nobody needs it.
        public static void Hide(ShopPanelUI card, float at)
        {
            AccessTools.Field(typeof(ShopPanelUI), "hideOffset").SetValue(card, at);
            if ((bool)Hud.Get(card, "isVisible") || (bool)Hud.Get(card, "isTransitioning")) return;
            var c = ((RectTransform)Hud.Get(card, "container")).transform; var p = c.localPosition; c.localPosition = new Vector3(p.x, at, p.z);
        }
    }
}
