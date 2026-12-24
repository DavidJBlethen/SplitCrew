// What everyone sees: one camera per player, one set of readouts per player, and per-view labels for things in the world.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Aggro.Core;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.Rendering.Universal;

namespace SplitCrew
{
    static class View
    {
        static Camera _p1;
        static CameraController _ctl;
        static readonly Camera[] _cam = new Camera[Crew.Max];
        // Never draw: they only answer "where on the screen is this?" for each player's part of the screen.
        static readonly Camera[] _aim = new Camera[Crew.Max];
        static readonly FieldInfo CamF = AccessTools.Field(typeof(CameraController), "_cam");
        static readonly FieldInfo OffF = AccessTools.Field(typeof(CameraController), "offset");
        static readonly FieldInfo LerpF = AccessTools.Field(typeof(CameraController), "lerpSpeed");
        static int _key = -1;

        // The game's zoom is an angle from top to bottom of the picture, so a view that is wide but only half as high
        // showed everything tiny. Those views get a narrower angle.
        public static float Wide = .55f;
        static readonly FieldInfo FovF = AccessTools.Field(typeof(CameraController), "fov"), FastF = AccessTools.Field(typeof(CameraController), "vcFovAffectThresholdSpeed");
        static readonly FieldInfo MoreF = AccessTools.Field(typeof(CameraController), "fovMaxSpeedOffset"), EaseF = AccessTools.Field(typeof(CameraController), "fovLerpSpeed");
        // What each camera would have on a full screen: a little wider when driving fast or drifting.
        static readonly float[] _lens = new float[Crew.Max];
        static float Fit(float lens, Rect a) { return a.width < a.height * 1.5f ? lens : 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(lens * Mathf.Deg2Rad / 2) * Wide); }
        static float Lens(int slot)
        {
            var v = Crew.Body(slot).GetComponent<VehicleController>(); float fov = (float)FovF.GetValue(_ctl), more = (float)MoreF.GetValue(_ctl), speed = v.velocitySync.magnitude / v.maxSpeedForward;
            float to = v.drifting ? fov + more : speed > (float)FastF.GetValue(_ctl) ? fov + more * speed : fov;
            return Mathf.Lerp(_lens[slot], to, (float)EaseF.GetValue(_ctl) * Time.deltaTime);
        }
        // Runs right before the game works on player 1's camera; it goes on from the angle it finds there.
        public static void Before() { if (_p1 != null && _lens[0] > 0) _p1.fieldOfView = _lens[0]; _lens[0] = 0; }

        public static bool Split { get; private set; }
        public static readonly List<int> Slots = new List<int> { 0 };
        // Parts of the screen as people see it (0,0 = bottom left), by slot.
        public static readonly Rect[] Area = new Rect[Crew.Max];

        // Four: a grid. Three: player 1 keeps a whole half and the others share the rest.
        public static Rect[] Layout(int n, bool stacked)
        {
            var all = new Rect(0, 0, 1, 1);
            Rect left = new Rect(0, 0, .5f, 1), right = new Rect(.5f, 0, .5f, 1), top = new Rect(0, .5f, 1, .5f), low = new Rect(0, 0, 1, .5f);
            Rect tl = new Rect(0, .5f, .5f, .5f), tr = new Rect(.5f, .5f, .5f, .5f), bl = new Rect(0, 0, .5f, .5f), br = new Rect(.5f, 0, .5f, .5f);
            if (n <= 1) return new[] { all };
            if (n == 2) return stacked ? new[] { top, low } : new[] { left, right };
            if (n == 3) return stacked ? new[] { top, bl, br } : new[] { left, tr, br };
            return new[] { tl, tr, bl, br };
        }

        // Readouts shrink a little where the view is a quarter of the screen.
        public static float Zoom(int slot) { return Slots.Count > 1 && Area[slot].width * Area[slot].height < .3f ? .7f : 1f; }

        public static void On(int slot)
        {
            _ctl = UnityEngine.Object.FindObjectOfType<CameraController>();
            if (_ctl == null) { Plugin.Log.LogWarning("No CameraController"); return; }
            _p1 = (Camera)CamF.GetValue(_ctl);
            var c = _cam[slot] = New("SplitCrew P" + (slot + 1) + " Camera");
            var a = _p1.GetUniversalAdditionalCameraData();
            var b = c.GetUniversalAdditionalCameraData();
            b.renderPostProcessing = a.renderPostProcessing;
            b.antialiasing = a.antialiasing;
            b.antialiasingQuality = a.antialiasingQuality;
            b.volumeLayerMask = a.volumeLayerMask;
            b.renderShadows = a.renderShadows;
            b.requiresDepthOption = a.requiresDepthOption;
            b.requiresColorOption = a.requiresColorOption;
            b.dithering = a.dithering;
            c.depth = _p1.depth + 0.01f * slot;
            Snap(slot);
        }

        static Camera New(string name)
        {
            var go = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, _p1.gameObject.scene);
            var c = go.AddComponent<Camera>(); c.CopyFrom(_p1); return c;
        }

        public static void Off(int slot)
        {
            if (_cam[slot] != null) UnityEngine.Object.Destroy(_cam[slot].gameObject);
            _cam[slot] = null;
            if (!_cam.Any(c => c != null)) Restore();
        }

        static void Restore()
        {
            Split = false; _key = -1; Slots.Clear(); Slots.Add(0);
            if (_p1 != null) _p1.rect = new Rect(0, 0, 1, 1);
            Floaters.Clear(); Tags.Tick();
        }

        // A renderer rebuilds all its buffers whenever the next view has another size. With one half and two
        // quarters that happens several times a frame (24 fps instead of 90), so the quarters get a renderer of their own.
        static readonly FieldInfo IndexF = AccessTools.Field(typeof(UniversalAdditionalCameraData), "m_RendererIndex");
        static readonly FieldInfo DataF = AccessTools.Field(typeof(UniversalRenderPipelineAsset), "m_RendererDataList");
        static readonly FieldInfo MadeF = AccessTools.Field(typeof(UniversalRenderPipelineAsset), "m_Renderers");
        static readonly FieldInfo DefaultF = AccessTools.Field(typeof(UniversalRenderPipelineAsset), "m_DefaultRendererIndex");
        // Per quality level, because each has its own settings object.
        static readonly Dictionary<UniversalRenderPipelineAsset, int> _extra = new Dictionary<UniversalRenderPipelineAsset, int>();

        // The add-on effects hold buffers too, so those are copied as well. Pairs: the game's own effect and its copy.
        static readonly List<KeyValuePair<ScriptableRendererFeature, ScriptableRendererFeature>> _effects = new List<KeyValuePair<ScriptableRendererFeature, ScriptableRendererFeature>>();
        static ScriptableRendererData Twin(ScriptableRendererData data)
        {
            var twin = UnityEngine.Object.Instantiate(data); UnityEngine.Object.DontDestroyOnLoad(twin);
            var list = (List<ScriptableRendererFeature>)AccessTools.Field(typeof(ScriptableRendererData), "m_RendererFeatures").GetValue(twin);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == null) continue;
                var copy = UnityEngine.Object.Instantiate(list[i]); copy.name = list[i].name; UnityEngine.Object.DontDestroyOnLoad(copy);
                _effects.Add(new KeyValuePair<ScriptableRendererFeature, ScriptableRendererFeature>(list[i], copy));
                Plugin.Log.LogInfo("  effect " + list[i].GetType().Name + " \"" + list[i].name + "\" active=" + list[i].isActive);
                list[i] = copy;
            }
            return twin;
        }

        static void UseRenderer(Camera c, bool own)
        {
            int want = (int)IndexF.GetValue(_p1.GetUniversalAdditionalCameraData());
            var asset = UniversalRenderPipeline.asset;
            if (own && asset != null)
            {
                int at;
                if (!_extra.TryGetValue(asset, out at))
                {
                    var data = (ScriptableRendererData[])DataF.GetValue(asset); var made = (ScriptableRenderer[])MadeF.GetValue(asset);
                    int from = want < 0 ? (int)DefaultF.GetValue(asset) : want; at = data.Length;
                    DataF.SetValue(asset, data.Concat(new[] { Twin(data[from]) }).ToArray());
                    if (made != null) { Array.Resize(ref made, at + 1); MadeF.SetValue(asset, made); }
                    _extra[asset] = at;
                    Plugin.Log.LogInfo("Second renderer for the small views: " + at + " (like " + from + ")");
                }
                want = at;
                foreach (var e in _effects) if (e.Key != null && e.Value != null && e.Key.isActive != e.Value.isActive) e.Value.SetActive(e.Key.isActive);
            }
            var d = c.GetUniversalAdditionalCameraData();
            if ((int)IndexF.GetValue(d) != want) d.SetRenderer(want);
        }

        public static int SlotOf(Camera c) { for (int s = 1; s < Crew.Max; s++) if (_cam[s] != null && _cam[s] == c) return s; return 0; }
        public static Camera Of(int slot) { return slot == 0 ? _p1 : _cam[slot]; }
        // Only while split; otherwise the game's own camera is the right one for everybody.
        public static Camera Aim(int slot) { return Split ? _aim[slot] : null; }
        public static void Snap(int slot) { if (_cam[slot] == null) return; _cam[slot].transform.position = Goal(slot); _lens[slot] = (float)FovF.GetValue(_ctl); }
        static Vector3 Goal(int slot) { return Crew.Body(slot).transform.position + (Vector3)OffF.GetValue(_ctl); }

        // Runs right after the game has moved player 1's camera.
        public static void Follow()
        {
            if (_p1 == null || _ctl == null || !Crew.AnyAlive) return;
            bool split = _ctl.mode == CameraController.Mode.PlayerFollow, turned = split != Split; Split = split;
            int key = Plugin.Stacked.Value ? 1 : 0;
            for (int s = 1; s < Crew.Max; s++) if (Crew.G[s].Alive && _cam[s] != null) key |= 2 << s;
            if (key != _key)
            {
                _key = key; Slots.Clear();
                for (int s = 0; s < Crew.Max; s++) if (s == 0 || (key & (2 << s)) != 0) Slots.Add(s);
                var l = Layout(Slots.Count, Plugin.Stacked.Value);
                for (int i = 0; i < Slots.Count; i++) Area[Slots[i]] = l[i];
                turned = true;
            }
            if (turned) Hud.Place();
            foreach (int s in Slots)
            {
                var a = Split ? Area[s] : new Rect(0, 0, 1, 1);
                var c = s == 0 ? _p1 : _cam[s];
                // The cameras draw into a texture that is shown flipped, so "top" is its low half.
                c.rect = new Rect(a.x, 1 - a.y - a.height, a.width, a.height);
                _lens[s] = s == 0 ? c.fieldOfView : Lens(s); c.fieldOfView = Fit(_lens[s], a);
                if (s > 0)
                {
                    c.enabled = Split;
                    if (c.targetTexture != _p1.targetTexture) c.targetTexture = _p1.targetTexture;
                    UseRenderer(c, Slots.Count == 3);
                    c.cullingMask = _p1.cullingMask;
                    c.transform.rotation = _p1.transform.rotation;
                    c.transform.position = Vector3.Lerp(c.transform.position, Goal(s), (float)LerpF.GetValue(_ctl) * Time.deltaTime);
                }
                if (_aim[s] == null) { _aim[s] = New("SplitCrew P" + (s + 1) + " Aim"); _aim[s].enabled = false; }
                var m = _aim[s];
                if (m.targetTexture != c.targetTexture) m.targetTexture = c.targetTexture;
                m.rect = a; m.fieldOfView = c.fieldOfView; m.transform.SetPositionAndRotation(c.transform.position, c.transform.rotation);
            }
            Hud.Tick();
            Tags.Tick();
        }
    }

    // Player 1 keeps the game's own readouts; everyone else gets copies that are run from here,
    // because the game only runs the ones it registered itself.
    static class Hud
    {
        class Item { public int Slot; public Type Kind; public RectTransform T, Box; public Vector3 Home, Size, BoxSize; public float Hide; public ShopPanelUI Card; public bool Follows; public EntityBehaviourBase[] Parts; }
        static readonly List<Item> _items = new List<Item>();
        // The second group sits over things in the world; the game moves those itself.
        static readonly Type[] Fixed = { typeof(NitroUI), typeof(PlayerStressUI) }, Following = { typeof(HazardIconManagerUI), typeof(HotkeyHintsUI) }, Cards = { typeof(ShopPanelUI) };

        static readonly Action<EntityBehaviourBase>[] _start = Calls("OnInitializeBehaviour", "OnInitializeLateBehaviour", "OnEntityCreated", "OnEntityStart");
        static readonly Action<EntityBehaviourBase>[] _tick = Calls("OnUpdatePresentationEarly", "OnUpdatePresentation", "OnUpdatePresentationLate");
        static readonly Action<EntityBehaviourBase>[] _end = Calls("OnEntityDestroyed");
        static readonly HashSet<string> _told = new HashSet<string>();

        static Action<EntityBehaviourBase>[] Calls(params string[] names)
        {
            return names.Select(n => AccessTools.MethodDelegate<Action<EntityBehaviourBase>>(AccessTools.Method(typeof(EntityBehaviourBase), n), null, true)).ToArray();
        }

        public static object Get(object o, string f) { return AccessTools.Field(o.GetType(), f).GetValue(o); }
        static void Set(object o, string f, object v) { AccessTools.Field(o.GetType(), f).SetValue(o, v); }

        public static void On(int slot)
        {
            Off(slot);
            _items.RemoveAll(i => i.T == null);
            foreach (var kind in Fixed.Concat(Following).Concat(Cards))
            {
                var orig = _items.FirstOrDefault(i => i.Slot == 0 && i.Kind == kind && i.T != null);
                if (orig == null)
                {
                    var ui = UnityEngine.Object.FindObjectsOfType(kind).Cast<Component>().FirstOrDefault(c => Crew.SlotOf(c) == 0);
                    if (ui == null) { if (_told.Add(kind.Name)) Plugin.Log.LogInfo("No " + kind.Name + " in this scene"); continue; }
                    if (!SelfContained(ui)) { if (_told.Add(kind.Name)) Plugin.Log.LogWarning(kind.Name + " moves things outside itself; not copied"); continue; }
                    orig = Make(0, kind, (RectTransform)ui.transform);
                }
                var copy = (RectTransform)UnityEngine.Object.Instantiate(orig.T.gameObject, orig.T.parent).transform;
                copy.name = orig.T.name + " (P" + (slot + 1) + ")"; copy.SetSiblingIndex(orig.T.GetSiblingIndex() + 1);
                Crew.Own(copy.gameObject, slot);
                var item = Make(slot, kind, copy);
                item.Home = orig.Home; item.Size = orig.Size; item.BoxSize = orig.BoxSize; item.Hide = orig.Hide;
                Begin(item);
            }
            Place();
        }

        static Item Make(int slot, Type kind, RectTransform t)
        {
            var it = new Item { Slot = slot, Kind = kind, T = t, Home = t.localPosition, Size = t.localScale, Follows = Following.Contains(kind) };
            var box = it.Follows ? Get(t.GetComponent(kind), "container") as RectTransform : null;
            if (box != null && box.IsChildOf(t)) { it.Box = box; it.BoxSize = box.localScale; }
            it.Card = t.GetComponent<ShopPanelUI>(); if (it.Card != null) it.Hide = (float)Get(it.Card, "hideOffset");
            _items.Add(it); return it;
        }

        // A copy may only move its own parts, never player 1's.
        static bool SelfContained(Component ui)
        {
            foreach (var f in ui.GetType().GetFields(AccessTools.all).Where(f => !f.IsStatic && f.Name != "container" && (f.FieldType == typeof(RectTransform) || f.FieldType == typeof(Transform) || f.FieldType == typeof(EaseUI))))
            {
                var c = f.GetValue(ui) as Component;
                if (c != null && !c.transform.IsChildOf(ui.transform)) return false;
            }
            return true;
        }

        static void Run(Action<EntityBehaviourBase>[] calls, Item it, bool all)
        {
            Ctx.Push(it.Slot);
            try
            {
                foreach (var call in calls)
                    foreach (var p in it.Parts)
                    {
                        if (p == null || !(all || p.isActiveAndEnabled)) continue;
                        try { call(p); }
                        catch (Exception e) { if (_told.Add(p.GetType().Name)) Plugin.Log.LogError("Player " + (it.Slot + 1) + " HUD, " + p.GetType().Name + ": " + e); }
                    }
            }
            finally { Ctx.Pop(); }
        }

        static void Begin(Item it)
        {
            it.Parts = it.T.GetComponentsInChildren<EntityBehaviourBase>(true);
            // The copy was taken mid-game: forget whatever player 1's display was showing.
            foreach (var p in it.Parts)
            {
                if (p is EaseUI && (bool)Get(p, "startHidden")) { Set(p, "visible", false); Set(p, "transitioning", false); Set(p, "show", false); }
                if (p is ShopPanelUI) foreach (var f in new[] { "shouldDisplay", "isTransitioning", "isVisible" }) Set(p, f, false);
                if (p is NitroBarUI) { ((RectTransform)Get(p, "rect")).localScale = Vector3.one; ((Behaviour)Get(p, "flash")).enabled = false; }
            }
            Run(_start, it, true);
        }

        // Every frame, after all cameras have moved.
        public static void Tick()
        {
            ShopCards.Tick();
            foreach (var it in _items) if (it.Slot > 0 && it.T != null && it.T.gameObject.activeInHierarchy) Run(_tick, it, false);
            foreach (var it in _items) if (it.Card != null && View.Slots.Count > 1 && View.Area[it.Slot].height < 1) ShopCards.Hold(it.Card);
        }

        // Corner readouts keep their distance to the nearest edges of their player's part of the screen.
        public static void Place()
        {
            foreach (var it in _items)
            {
                if (it.T == null) continue;
                float k = View.Slots.Count < 2 ? 1 : View.Zoom(it.Slot);
                if (it.Follows) { if (it.Box != null) it.Box.localScale = it.BoxSize * k; continue; }
                var root = (RectTransform)it.T.GetComponentInParent<Canvas>().rootCanvas.transform;
                it.T.localPosition = it.Home; it.T.localScale = it.Size;
                // One picture for everybody (reports, votes): just player 1's, where the game has it.
                if (!View.Split) { if (it.Slot > 0) it.T.localScale = Vector3.zero; else if (it.Card != null) ShopCards.Hide(it.Card, it.Hide); continue; }
                if (!View.Slots.Contains(it.Slot) || View.Slots.Count < 2) continue;
                if (it.Card != null) { ShopCards.Place(it.Card, it.T, it.Size, it.Home, it.Hide, root, View.Area[it.Slot]); continue; }
                Vector2 full = root.rect.size, mid = root.rect.center, at = (Vector2)Centre(root, it.T) - mid;
                var a = View.Area[it.Slot];
                it.T.localScale = it.Size * k;
                var goal = mid + new Vector2(Edge(at.x, full.x, a.x, a.width, k), Edge(at.y, full.y, a.y, a.height, k));
                Vector3 by = goal - (Vector2)Centre(root, it.T);
                it.T.localPosition += it.T.parent.InverseTransformVector(root.TransformVector(by));
            }
        }

        public static ShopPanelUI Card(int slot) { foreach (var it in _items) if (it.Slot == slot && it.Card != null) return it.Card; return null; }

        static Vector3 Centre(Transform root, RectTransform t) { return root.InverseTransformPoint(t.TransformPoint(t.rect.center)); }

        static float Edge(float at, float full, float from, float size, float k)
        {
            float lo = (from - .5f) * full, hi = lo + size * full;
            if (Mathf.Abs(at) < full * .12f) return (lo + hi) / 2 + at * k;
            return at > 0 ? hi - (full / 2 - at) * k : lo + (full / 2 + at) * k;
        }

        public static void Off(int slot)
        {
            foreach (var it in _items.Where(i => i.Slot == slot).ToArray())
            {
                if (it.T != null) { Run(_end, it, true); UnityEngine.Object.Destroy(it.T.gameObject); }
                _items.Remove(it);
            }
            if (_items.Any(i => i.Slot > 0)) return;
            foreach (var it in _items)
            {
                if (it.T == null) continue;
                if (it.Follows) { if (it.Box != null) it.Box.localScale = it.BoxSize; }
                else { it.T.localPosition = it.Home; it.T.localScale = it.Size; if (it.Card != null) ShopCards.Hide(it.Card, it.Hide); }
            }
            _items.Clear();
        }
    }

    // Labels that belong to things in the world (prices, orders, arrows to what is off screen).
    // The game places one set for one camera. Here every view gets its own set: player 1 the real
    // ones, everyone else look-alikes that are kept in step with them.
    static class Floaters
    {
        class Node { public Transform A, B; public int Kids; public UnityEngine.UI.Image Ia, Ib; public TMPro.TMP_Text Ta, Tb; public CanvasGroup Ga, Gb; public int Show; }
        class Copy { public FloaterUI Src; public RectTransform T; public Transform Arrow; public Node[] Nodes; public int Seen; public Entity Who; public bool HasWho; }
        static readonly Dictionary<FloaterUI, Copy>[] _copies = { null, new Dictionary<FloaterUI, Copy>(), new Dictionary<FloaterUI, Copy>(), new Dictionary<FloaterUI, Copy>() };
        static readonly RectTransform[] _box = new RectTransform[Crew.Max];
        static readonly FieldInfo CamF = AccessTools.Field(typeof(GameUtil), "<mainCamera>k__BackingField");
        static RectTransform _home; static Transform _attic;

        public static void Apply()
        {
            Plugin.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FloaterManagerUI), "UpdateFloaters"), new HarmonyMethod(typeof(Floaters), "Update"));
            // Everything else that asks where on the screen something is gets the answer for the player it is asking for.
            foreach (var m in new[] { AccessTools.DeclaredMethod(typeof(HazardIconManagerUI), "OnUpdatePresentationLate"),
                AccessTools.DeclaredMethod(typeof(HotkeyHintsUI), "SetTargetPosition"), AccessTools.DeclaredMethod(typeof(NamePlateUI), "SetTargetPosition"),
                AccessTools.DeclaredMethod(typeof(TransactionUI), "SetTargetPosition"), AccessTools.DeclaredMethod(typeof(Bees), "SetTargetPosition") })
                if (m != null) Plugin.Harmony.Patch(m, new HarmonyMethod(typeof(Floaters), "Aim"), null, null, new HarmonyMethod(typeof(Floaters), "Unaim"), null);
        }

        static void Aim(out object __state)
        {
            __state = null; var c = View.Aim(Ctx.Cur); if (c == null) return;
            __state = CamF.GetValue(null); CamF.SetValue(null, c);
        }
        static void Unaim(object __state) { if (__state != null) CamF.SetValue(null, __state); }

        static bool Update(FloaterManagerUI __instance)
        {
            if (!View.Split || View.Slots.Count < 2 || View.Aim(0) == null) { Clear(); return true; }
            var home = _home = (RectTransform)Hud.Get(__instance, "container");
            var list = (List<FloaterUI>)Hud.Get(__instance, "floaters");
            var lift = (Vector3)Hud.Get(__instance, "targetOffset"); float reach = (float)Hud.Get(__instance, "arrowOffset");
            var root = (RectTransform)home.GetComponentInParent<Canvas>().rootCanvas.transform;
            var inset = Vector2.Max(Vector2.zero, (root.rect.size - home.rect.size) / 2);
            for (int s = 1; s < Crew.Max; s++) if (_box[s] != null) _box[s].gameObject.SetActive(View.Slots.Contains(s));
            foreach (int s in View.Slots)
            {
                var cam = View.Aim(s); if (cam == null) continue;
                float k = View.Zoom(s); var a = View.Area[s];
                var box = s == 0 ? home : Box(s, home); box.localScale = Vector3.one * k;
                Vector2 size = root.rect.size, mid = root.rect.min + Vector2.Scale(a.center, size), half = Vector2.Scale(a.size, size) / 2 - inset * k;
                foreach (var f in list)
                {
                    if (f == null) continue;
                    Copy copy = null;
                    if (s > 0) { copy = Sync(s, f, box); if (copy == null) continue; }
                    var v = cam.WorldToViewportPoint(f.targetWorldPosition + lift + f.offset);
                    var d = Vector2.Scale(new Vector2(v.x - .5f, v.y - .5f), Vector2.Scale(a.size, size)) * (v.z < 0 ? -1 : 1);
                    bool on = v.z > 0 && Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.y) <= half.y;
                    var dir = d.sqrMagnitude > .001f ? d.normalized : Vector2.up;
                    if (!on) d = dir * Mathf.Min(half.x / Mathf.Max(.0001f, Mathf.Abs(dir.x)), half.y / Mathf.Max(.0001f, Mathf.Abs(dir.y)));
                    var t = s == 0 ? f.transform : copy.T;
                    t.localPosition = box.InverseTransformPoint(root.TransformPoint(mid + d));
                    if (s == 0) f.onScreen = on; else foreach (var n in copy.Nodes) if (n.Show != 0) n.B.localScale = Vector3.one * (n.Show > 0 == on ? 1 : 0);
                    var arrow = s == 0 ? f.arrow : copy.Arrow; if (arrow == null) continue;
                    arrow.localPosition = dir * reach; arrow.up = dir;
                    if (arrow.gameObject.activeSelf == on) arrow.gameObject.SetActive(!on);
                }
                if (s > 0) foreach (var c in _copies[s].Values.Where(c => c.Src == null || c.Seen != Time.frameCount).ToArray()) Drop(s, c);
            }
            return false;
        }

        static RectTransform Box(int s, RectTransform home)
        {
            if (_box[s] != null && _box[s].parent == home.parent) return _box[s];
            if (_box[s] != null) UnityEngine.Object.Destroy(_box[s].gameObject);
            _copies[s].Clear();
            var b = new GameObject(home.name + " (P" + (s + 1) + ")", typeof(RectTransform)).GetComponent<RectTransform>();
            b.gameObject.layer = home.gameObject.layer; b.SetParent(home.parent, false); b.SetSiblingIndex(home.GetSiblingIndex() + 1);
            b.anchorMin = home.anchorMin; b.anchorMax = home.anchorMax; b.pivot = home.pivot; b.sizeDelta = home.sizeDelta; b.localPosition = home.localPosition;
            return _box[s] = b;
        }

        static Copy Sync(int s, FloaterUI f, RectTransform box)
        {
            Copy c; bool seen = f.gameObject.activeInHierarchy && f.transform.localScale.x > .001f;
            if (_copies[s].TryGetValue(f, out c))
            {
                c.Seen = Time.frameCount;
                foreach (var n in c.Nodes) if (n.A == null || n.B == null || n.A.childCount != n.Kids) { Drop(s, c); c = null; break; }
            }
            if (c != null && c.HasWho && c.Who == Crew.G[s].Entity) seen = false;    // nobody needs a pointer to themselves
            if (!seen) { if (c != null && c.T.gameObject.activeSelf) c.T.gameObject.SetActive(false); return null; }
            if (c == null) c = Make(s, f, box);
            if (!c.T.gameObject.activeSelf) c.T.gameObject.SetActive(true);
            for (int i = 0; i < c.Nodes.Length; i++)
            {
                var n = c.Nodes[i];
                if (i > 0 && n.B != c.Arrow)
                {
                    if (n.A.gameObject.activeSelf != n.B.gameObject.activeSelf) n.B.gameObject.SetActive(n.A.gameObject.activeSelf);
                    if (n.A.localPosition != n.B.localPosition) n.B.localPosition = n.A.localPosition;
                    if (n.A.localRotation != n.B.localRotation) n.B.localRotation = n.A.localRotation;
                }
                if (n.Show == 0 && n.A.localScale != n.B.localScale) n.B.localScale = n.A.localScale;
                if (n.Ia != null && n.Ib != null)
                {
                    if (n.Ia.enabled != n.Ib.enabled) n.Ib.enabled = n.Ia.enabled;
                    if (n.Ia.sprite != n.Ib.sprite) n.Ib.sprite = n.Ia.sprite;
                    if (n.Ia.color != n.Ib.color) n.Ib.color = n.Ia.color;
                    if (n.Ia.fillAmount != n.Ib.fillAmount) n.Ib.fillAmount = n.Ia.fillAmount;
                }
                if (n.Ta != null && n.Tb != null)
                {
                    if (n.Ta.enabled != n.Tb.enabled) n.Tb.enabled = n.Ta.enabled;
                    if (n.Ta.text != n.Tb.text) n.Tb.text = n.Ta.text;
                    if (n.Ta.color != n.Tb.color) n.Tb.color = n.Ta.color;
                }
                if (n.Ga != null && n.Gb != null && n.Ga.alpha != n.Gb.alpha) n.Gb.alpha = n.Ga.alpha;
            }
            return c;
        }

        static Copy Make(int s, FloaterUI f, RectTransform box)
        {
            // Made under a switched-off parent, so none of the game's scripts on it ever wake up.
            if (_attic == null) { var g = new GameObject("SplitCrew attic"); g.SetActive(false); UnityEngine.Object.DontDestroyOnLoad(g); _attic = g.transform; }
            var go = UnityEngine.Object.Instantiate(f.gameObject, _attic); go.name = f.name + " (P" + (s + 1) + ")";
            Transform[] a = f.GetComponentsInChildren<Transform>(true), b = go.GetComponentsInChildren<Transform>(true);
            for (int pass = 0; pass < 3; pass++)
                foreach (var m in go.GetComponentsInChildren<Behaviour>(true).Reverse())
                    if (m != null && !(m is UnityEngine.UI.Graphic || m is CanvasGroup || m is Canvas || m is UnityEngine.UI.LayoutGroup || m is UnityEngine.UI.LayoutElement || m is UnityEngine.UI.ContentSizeFitter || m is UnityEngine.UI.Mask || m is UnityEngine.UI.RectMask2D || m is UnityEngine.UI.BaseMeshEffect))
                        UnityEngine.Object.DestroyImmediate(m);
            var c = new Copy { Src = f, T = (RectTransform)go.transform, Seen = Time.frameCount };
            var onT = Named(f, "visibleOnScreenTransforms"); var offT = Named(f, "visibleOffScreenTransforms");
            c.Nodes = a.Select((x, i) => new Node { A = x, B = b[i], Kids = x.childCount, Ia = x.GetComponent<UnityEngine.UI.Image>(), Ib = b[i].GetComponent<UnityEngine.UI.Image>(), Ta = x.GetComponent<TMPro.TMP_Text>(), Tb = b[i].GetComponent<TMPro.TMP_Text>(), Ga = x.GetComponent<CanvasGroup>(), Gb = b[i].GetComponent<CanvasGroup>(), Show = onT.Contains(x) ? 1 : offT.Contains(x) ? -1 : 0 }).ToArray();
            if (f.arrow != null) { int at = Array.IndexOf(a, f.arrow); if (at >= 0) c.Arrow = b[at]; }
            var who = f.GetComponentInChildren<PlayerFloaterUI>(true);
            if (who != null) { c.HasWho = true; c.Who = (Entity)Hud.Get(who, "playerEntity"); }
            c.T.SetParent(box, false);
            _copies[s][f] = c; return c;
        }

        static List<Transform> Named(FloaterUI f, string field) { return (List<Transform>)Hud.Get(f, field) ?? new List<Transform>(); }

        static void Drop(int s, Copy c)
        {
            if (c.T != null) UnityEngine.Object.Destroy(c.T.gameObject);
            var key = _copies[s].FirstOrDefault(p => p.Value == c).Key; if (!ReferenceEquals(key, null)) _copies[s].Remove(key);
        }

        // Back to one view: the game places its own labels again.
        public static void Clear()
        {
            if (_home != null) _home.localScale = Vector3.one;
            _home = null;
            for (int s = 1; s < Crew.Max; s++) if (_box[s] != null && _box[s].gameObject.activeSelf) _box[s].gameObject.SetActive(false);
        }

        public static int Count(int slot) { return _copies[slot].Values.Count(c => c.T != null && c.T.gameObject.activeSelf); }
    }
}
