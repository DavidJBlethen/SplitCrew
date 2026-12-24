// Who is playing: the "local player" switch, controller assignment, and the extra players (slots 1-3; player 1 is slot 0).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Aggro.Core;
using Aggro.Core.Networking;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.Rendering.Universal;

namespace SplitCrew
{
    // The "who is the local player right now" switch. 0 = player 1.
    static class Ctx
    {
        static readonly Stack<int> _stack = new Stack<int>();
        // Written at startup, because this runs hundreds of times a frame: sets all of the input map's actions at once.
        static Action<AggroInput, InputAction[]> _put;
        static FieldInfo[] _fields;
        static readonly InputAction[][] _acts = new InputAction[Crew.Max][];
        // Steering style and prompts depend on "keyboard or gamepad"; extra players are always on a gamepad.
        static readonly Action<InputMode> SetMode = MakeSetMode();
        public static readonly InputMode PadMode = Enum.GetValues(typeof(InputMode)).Cast<InputMode>().First(v => v.ToString().IndexOf("pad", StringComparison.OrdinalIgnoreCase) >= 0 || v.ToString().IndexOf("controller", StringComparison.OrdinalIgnoreCase) >= 0);
        static InputMode _p1Mode;

        static Action<InputMode> MakeSetMode()
        {
            var m = new DynamicMethod("SplitCrewSetMode", null, new[] { typeof(InputMode) }, typeof(AggroInputManager).Module, true);
            var g = m.GetILGenerator();
            g.Emit(OpCodes.Ldarg_0); g.Emit(OpCodes.Stsfld, AccessTools.Field(typeof(AggroInputManager), "<mode>k__BackingField")); g.Emit(OpCodes.Ret);
            return (Action<InputMode>)m.CreateDelegate(typeof(Action<InputMode>));
        }

        static Action<AggroInput, InputAction[]> MakePut(FieldInfo[] fields)
        {
            var m = new DynamicMethod("SplitCrewPutActions", null, new[] { typeof(AggroInput), typeof(InputAction[]) }, typeof(AggroInput).Module, true);
            var g = m.GetILGenerator();
            for (int i = 0; i < fields.Length; i++)
            {
                g.Emit(OpCodes.Ldarg_0); g.Emit(OpCodes.Ldarg_1); g.Emit(OpCodes.Ldc_I4, i); g.Emit(OpCodes.Ldelem_Ref); g.Emit(OpCodes.Stfld, fields[i]);
            }
            g.Emit(OpCodes.Ret);
            return (Action<AggroInput, InputAction[]>)m.CreateDelegate(typeof(Action<AggroInput, InputAction[]>));
        }

        public static int Cur { get; private set; }

        public static void Bind(int slot, AggroInput input)
        {
            if (_put == null)
            {
                _fields = typeof(AggroInput).GetFields(AccessTools.all).Where(f => f.Name.StartsWith("m_Game_") && f.FieldType == typeof(InputAction)).ToArray();
                _put = MakePut(_fields);
                _acts[0] = _fields.Select(f => (InputAction)f.GetValue(AggroInputManager.input)).ToArray();
            }
            _acts[slot] = _fields.Select(f => (InputAction)f.GetValue(input)).ToArray();
        }

        // Nests: one player's code can set off another's.
        public static void Push(int slot) { _stack.Push(Cur); Switch(slot); }
        public static void Pop() { Switch(_stack.Pop()); }

        static void Switch(int to)
        {
            if (to == Cur) return;
            if (Cur == 0) _p1Mode = AggroInputManager.mode;
            SetMode(to == 0 ? _p1Mode : PadMode);
            Cur = to;
            if (_acts[to] != null) _put(AggroInputManager.input, _acts[to]);
        }
    }

    // Which controller belongs to whom.
    static class Pads
    {
        public static readonly Gamepad[] Of = new Gamepad[Crew.Max];
        static readonly AggroInput[] _inputs = new AggroInput[Crew.Max];
        public static Gamepad P1 { get { return Of[0]; } }
        public static Gamepad P2 { get { return Of[1]; } }
        static bool _dirty = true, _hooked, _kb;
        static int _turn;
        // At the title, while loading and in the pause menu every controller works the menus; they are split up once there are forklifts, parked or driving.
        public static bool Shared { get; private set; }

        // Controllers that Windows does not present as Xbox or PlayStation ones are left to Steam Input to translate.
        public static Gamepad[] Usable() { return Gamepad.all.ToArray(); }

        // For the log: what is connected, and what the game cannot use.
        static string Describe()
        {
            return string.Join("; ", InputSystem.devices.Where(d => d is Gamepad || d is Joystick).Select(d => d.displayName + " [" + d.layout + (d is Gamepad ? "" : ", not usable; try starting the game through Steam") + "]").ToArray());
        }

        // Player 1 is on the keyboard and nobody else is in. Then every controller still works for player 1 too, as the game
        // has it, except that Start on one means "I want to join".
        static bool Loose { get { return Plugin.P1Keyboard.Value && !Crew.Expected; } }
        // Everybody has their own controls.
        public static bool Divided { get { return !Shared && !Loose && Of.Skip(1).Any(p => p != null); } }

        static ReadOnlyArray<InputDevice> P1Devices(Gamepad[] use) { return new ReadOnlyArray<InputDevice>(InputSystem.devices.Where(d => !(d is Gamepad || d is Joystick) || (use.Contains(d) && Array.IndexOf(Of, d) < 1)).ToArray()); }

        // Buttons on screen are worked through a list of actions of their own. In the lobby those belong to player 1
        // alone: somebody else's A would press "clock in" for them. Other menus stay open to every controller.
        static InputActionAsset _menus; static bool _menusOwn, _menusDirty;
        static void Menus()
        {
            var es = UnityEngine.EventSystems.EventSystem.current; var m = es == null ? null : es.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            bool own = Lobby.Here && Divided;
            if (m == null || m.actionsAsset == null || (m.actionsAsset == _menus && own == _menusOwn && !_menusDirty)) return;
            // The game makes a new list each time it switches menus on.
            _menus = m.actionsAsset; _menusOwn = own; _menusDirty = false;
            if (m.actionsAsset == AggroInputManager.input.asset) return;
            // Actions that are switched on keep the controllers they already had, so switch them off for a moment.
            var on = m.actionsAsset.Where(x => x.enabled).ToArray(); m.actionsAsset.Disable();
            if (own) m.actionsAsset.devices = P1Devices(Usable()); else m.actionsAsset.devices = null;
            foreach (var x in on) x.Enable();
        }

        static bool Everybodys { get { return Pause.Up || (!Crew.CanSpawn() && !Lobby.Here); } }

        // The pause menu opened or closed. Actions that are switched on would keep the controllers they had.
        public static void MenuMoved()
        {
            if (AggroInputManager.input == null || Everybodys == Shared) return;
            Shared = !Shared;
            var on = AggroInputManager.input.asset.actionMaps.Where(m => m.enabled).ToArray(); foreach (var m in on) m.Disable();
            Share();
            foreach (var m in on) m.Enable();
        }

        static void Share()
        {
            _menusDirty = true;
            var input = AggroInputManager.input;
            var use = Usable();
            // Nothing to divide: exactly what the game does by itself.
            if (!Divided) { input.devices = null; return; }
            input.devices = P1Devices(use);
            if (_kb) AggroInputManager.ChangeMode(CorePatches.KeyboardMode);
        }

        public static void Tick()
        {
            if (AggroInputManager.input == null) return;
            Pause.Tick(); MenuMoved(); Watch();
            if (Session.Active && Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame && Usable().Length > 0)
            {
                Plugin.P1Keyboard.Value = !Plugin.P1Keyboard.Value;
                SplitUi.I.Toast(Plugin.P1Keyboard.Value ? "Player 1: keyboard" : "Player 1: controller");
            }
            if (!_hooked)
            {
                _hooked = true;
                InputSystem.onDeviceChange += (d, c) => { if (c == InputDeviceChange.Added || c == InputDeviceChange.Removed || c == InputDeviceChange.Disconnected || c == InputDeviceChange.Reconnected) _dirty = true; };
            }
            bool shared = Everybodys, changed = shared != Shared || Loose != _loose;
            Shared = shared; _loose = Loose;
            if (_dirty || _turn != Plugin.Turn.Value || _kb != Plugin.P1Keyboard.Value) Assign();
            else if (changed) Share();
            Menus(); StartJoins(Loose && !Shared && P2 != null && Free);
            // The others' driving maps follow player 1's, so menus and cutscenes stop everyone.
            for (int s = 1; s < Crew.Max; s++)
            {
                if (_inputs[s] == null) continue;
                bool want = Crew.G[s].Alive && AggroInputManager.input.Game.enabled;
                if (want && !_inputs[s].Game.enabled) _inputs[s].Game.Enable();
                else if (!want && _inputs[s].Game.enabled) _inputs[s].Game.Disable();
            }
        }

        // ---- what player 1 uses ---------------------------------------------------------------

        static Gamepad _first; static bool _loose;
        static float _keysAt = -99; static readonly Dictionary<Gamepad, float> _usedAt = new Dictionary<Gamepad, float>(), _drove = new Dictionary<Gamepad, float>(); static float _keysDrove;
        static readonly HashSet<Key> NotPlaying = new HashSet<Key> { Key.LeftAlt, Key.RightAlt, Key.Tab, Key.LeftMeta, Key.RightMeta, Key.PrintScreen, Key.Escape, Key.F8, Key.F9 };

        static bool KeysUsed()
        {
            var k = Keyboard.current; var m = Mouse.current;
            return (m != null && (m.leftButton.isPressed || m.rightButton.isPressed || m.leftButton.wasReleasedThisFrame)) || (k != null && k.anyKey.isPressed && k.allKeys.Any(x => x != null && x.isPressed && !NotPlaying.Contains(x.keyCode)));
        }

        // Start and Select are for joining and leaving, so they do not say who player 1 is.
        static bool Used(Gamepad p)
        {
            return p.leftStick.ReadValue().sqrMagnitude > .16f || p.rightStick.ReadValue().sqrMagnitude > .16f || p.leftTrigger.isPressed || p.rightTrigger.isPressed || p.leftShoulder.isPressed || p.rightShoulder.isPressed
                || p.buttonSouth.isPressed || p.buttonEast.isPressed || p.buttonWest.isPressed || p.buttonNorth.isPressed || p.dpad.ReadValue() != Vector2.zero;
        }

        static float At(Dictionary<Gamepad, float> d, Gamepad p, float none) { float t; return p != null && d.TryGetValue(p, out t) ? t : none; }

        static void Watch()
        {
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime; bool keys = KeysUsed(); var pads = Usable();
            if (keys) _keysAt = now;
            foreach (var p in pads) if (Used(p)) _usedAt[p] = now;
            // Alone and driving: whoever changes between keyboard and controller takes "player 1" along, so that Start on it
            // pauses again. Only when it is clearly meant: the old one is left alone, the new one really drives.
            if (!Crew.CanSpawn() || Crew.Expected || !AggroInputManager.isPlayerInControl || SplitUi.I.IsOpen) { _keysDrove = 0; _drove.Clear(); return; }
            if (Plugin.P1Keyboard.Value)
            {
                if (keys) _drove.Clear();
                if (now - _keysAt < 3f) return;
                foreach (var p in pads)
                {
                    if (!Used(p)) continue;
                    if ((_drove[p] = At(_drove, p, 0) + dt) < 1.5f) continue;
                    _first = p; Plugin.Turn.Value = 0; Plugin.P1Keyboard.Value = false; _drove.Clear(); break;
                }
            }
            else
            {
                if (now - At(_usedAt, P1, -99) < 3f) _keysDrove = 0;
                else if (keys && (_keysDrove += dt) > 1.5f) { Plugin.P1Keyboard.Value = true; _keysDrove = 0; }
            }
        }

        // Offline Play was just chosen, with something: that is what player 1 plays with.
        public static void Launched()
        {
            float now = Time.unscaledTime;
            if (KeysUsed()) _keysAt = now;
            foreach (var p in Usable()) if (Used(p)) _usedAt[p] = now;
            var last = Usable().OrderByDescending(p => At(_usedAt, p, -99)).FirstOrDefault();
            _first = last != null && At(_usedAt, last, -99) >= _keysAt ? last : null;
            Plugin.P1Keyboard.Value = _first == null; Plugin.Turn.Value = 0; _dirty = true;
            Plugin.Log.LogInfo("Offline Play, started with " + (_first == null ? "keyboard or mouse" : _first.displayName));
        }

        // One controller can show up twice (its own and Steam's); both would press Start at once.
        static int _joinedAt = -9;
        public static bool MayJoin(Gamepad pad)
        {
            if (Pause.Near || Time.frameCount - _joinedAt < 3 || (P1 != null && P1.startButton.wasPressedThisFrame)) return false;
            // The menu that Start would close still belongs to whoever is playing alone.
            if (Loose && !Free) return false;
            _joinedAt = Time.frameCount; return true;
        }

        // While a free controller's Start means "join", it must not open the pause menu as well.
        static AggroInput _masked;
        static bool Free { get { return Lobby.Here ? Lobby.HasControl : AggroInputManager.isPlayerInControl; } }
        static void StartJoins(bool on)
        {
            var input = on ? AggroInputManager.input : null; if (input == _masked) return;
            foreach (var i in new[] { _masked, input })
                if (i != null) foreach (var a in i.asset.actionMaps.SelectMany(m => m.actions).Where(a => a.name == "OpenGameMenu"))
                    a.bindingMask = i == input ? InputBinding.MaskByGroup(i.KBMScheme.bindingGroup) : (InputBinding?)null;
            _masked = input;
        }

        static void Assign()
        {
            _dirty = false;
            bool kbChanged = _kb != Plugin.P1Keyboard.Value;
            // While people are playing, a dropout must not hand one player another one's controller.
            bool keep = Crew.AnyIn && _turn == Plugin.Turn.Value;
            var was = (Gamepad[])Of.Clone();
            _turn = Plugin.Turn.Value; _kb = Plugin.P1Keyboard.Value;
            // Player 1 has the one they started the game with.
            var pads = Usable().OrderBy(p => p == _first ? 0 : 1).ToArray();
            Plugin.Log.LogInfo("Game devices: " + Describe());
            Array.Clear(Of, 0, Of.Length);
            int first = _kb ? 1 : 0;
            if (keep)
            {
                for (int s = first; s < Crew.Max; s++) if (was[s] != null && pads.Contains(was[s])) Of[s] = was[s];
                var spare = new Queue<Gamepad>(pads.Where(p => Array.IndexOf(Of, p) < 0));
                foreach (int s in Enumerable.Range(first, Crew.Max - first).OrderBy(s => s == 0 || Crew.G[s].In ? 0 : 1).ThenBy(s => s))
                    if (Of[s] == null && spare.Count > 0) Of[s] = spare.Dequeue();
                // Player 1 just gave up the keyboard and every controller is taken: they get the last one.
                if (kbChanged && !_kb && Of[0] == null) { int last = Array.FindLastIndex(Of, p => p != null); if (last > 0) { Of[0] = Of[last]; Of[last] = null; } }
            }
            else for (int i = 0; i < pads.Length && first + i < Crew.Max; i++) Of[first + i] = pads[((i + _turn) % pads.Length + pads.Length) % pads.Length];
            Share(); Bind();
            if (P2 == null) { Plugin.Log.LogInfo("Controllers: " + pads.Length + ", none free for a second player"); return; }
            Plugin.Log.LogInfo("Controllers: " + string.Join(", ", Of.Select((p, i) => p == null ? (i == 0 && _kb ? "P1=keyboard" : null) : "P" + (i + 1) + "=" + p.displayName + " #" + p.deviceId).Where(x => x != null).ToArray()));
        }

        static void Bind()
        {
            for (int s = 1; s < Crew.Max; s++)
            {
                if (_inputs[s] == null)
                {
                    if (Of[s] == null) continue;
                    _inputs[s] = new AggroInput();
                    _inputs[s].bindingMask = InputBinding.MaskByGroup(_inputs[s].GamepadScheme.bindingGroup);
                    Ctx.Bind(s, _inputs[s]);
                }
                _inputs[s].devices = new ReadOnlyArray<InputDevice>(Of[s] == null ? new InputDevice[0] : new InputDevice[] { Of[s] });
            }
        }

        public static AggroInput Input(int slot) { return _inputs[slot]; }
        public static void Swap(int a, int b) { var t = Of[a]; Of[a] = Of[b]; Of[b] = t; Bind(); }

        public static void CopyRebinds(int slot) { _inputs[slot].asset.LoadBindingOverridesFromJson(AggroInputManager.input.asset.SaveBindingOverridesAsJson()); }
    }

    static class Crew
    {
        public const int Max = 4;
        // Index = slot. Slot 0 is player 1, who belongs to the game itself.
        public static readonly Guest[] G = { null, new Guest(1), new Guest(2), new Guest(3) };
        static readonly Dictionary<int, int> _owner = new Dictionary<int, int>();
        static readonly HashSet<MethodBase> _patched = new HashSet<MethodBase>();

        public static IEnumerable<Guest> Guests { get { return G.Skip(1); } }
        public static bool AnyAlive { get { return G[1].Alive || G[2].Alive || G[3].Alive; } }
        // Playing, or parked in the lobby.
        public static bool AnyIn { get { return G[1].In || G[2].In || G[3].In; } }
        // Also counts whoever is between the lobby and the run.
        public static bool Expected { get { return Guests.Any(g => g.In || g.Wanted || g.Go != null); } }
        public static int AliveCount { get { return (G[1].Alive ? 1 : 0) + (G[2].Alive ? 1 : 0) + (G[3].Alive ? 1 : 0); } }
        public static bool IsAlive(int slot) { return slot == 0 || G[slot].Alive; }

        public static int SlotOf(UnityEngine.Object o) { int s; return o != null && _owner.TryGetValue(o.GetInstanceID(), out s) ? s : 0; }
        public static void Disown(int slot) { foreach (var k in _owner.Where(p => p.Value == slot).Select(p => p.Key).ToArray()) _owner.Remove(k); }

        public static GameObject Body(int slot) { return slot > 0 ? G[slot].Go : NetworkClient.localPlayer == null ? null : NetworkClient.localPlayer.gameObject; }

        public static bool CanSpawn()
        {
            return Session.Active && NetworkServer.active && NetworkClient.localPlayer != null &&
                   NetworkClient.localPlayer.GetComponent<VehicleController>() != null;
        }

        public static void Tick()
        {
            foreach (var g in Guests) g.Tick();
        }

        // Any controller that is not driving yet takes the next free slot.
        public static void Join(int from)
        {
            if (!CanSpawn() && !Lobby.Open) return;
            var free = NextFree(); if (free == null) return;
            if (free.Slot < from) Pads.Swap(free.Slot, from);
            free.Join();
        }

        public static Guest NextFree() { return Guests.FirstOrDefault(g => !g.In && g.Go == null); }
        public static bool HasSpareController { get { return Guests.Any(g => !g.In && Pads.Of[g.Slot] != null); } }
        public static void Forget() { foreach (var g in Guests) g.Forget(); }
        public static void OnPlayersSpawned() { foreach (var g in Guests) if (g.Wanted) g.Spawn(); }
        public static void Removing() { foreach (var g in Guests) g.Despawn(); }

        // Room changes teleport one player per connection; the extra players share player 1's connection.
        public static void Teleport(IList<Transform> spots)
        {
            if (spots == null || spots.Count == 0) return;
            // Some levels have only two markers. Whoever is left over starts next to one, where the floor is clear.
            var used = Enumerable.Range(0, Mathf.Min(spots.Count, NetworkServer.connections.Count)).Select(i => spots[i].position).ToList();
            foreach (var g in Guests)
            {
                if (!g.Alive) continue;
                var t = spots[(NetworkServer.connections.Count + g.Slot - 1) % spots.Count]; var at = Clear(spots, t, used);
                used.Add(at); g.Teleport(at, t.rotation);
            }
        }

        static Vector3 Clear(IList<Transform> spots, Transform first, List<Vector3> used)
        {
            foreach (var s in spots) if (used.All(u => Guest.Flat(u - s.position) > 1.8f)) return s.position;
            foreach (float far in new[] { 2.2f, 3.2f, 4.4f })
                foreach (var s in new[] { first }.Concat(spots))
                    foreach (var dir in new[] { s.right, -s.right, -s.forward, s.forward })
                    {
                        var p = s.position + dir * far; var from = new Vector3(s.position.x, 1f, s.position.z);
                        if (used.All(u => Guest.Flat(u - p) > 1.8f) && !Blocked(from, dir, far) && Physics.Raycast(new Vector3(p.x, 1f, p.z), Vector3.down, 2f, -1, QueryTriggerInteraction.Ignore)) return p;
                    }
            return first.position;
        }

        // Anything solid between the marker and the new place, other than the players themselves (they are being moved right now).
        static bool Blocked(Vector3 from, Vector3 dir, float far)
        {
            return Physics.SphereCastAll(from, .7f, dir, far, -1, QueryTriggerInteraction.Ignore).Any(h => h.collider.GetComponentInParent<VehicleController>() == null);
        }

        // World objects that ask "is the local player near me?" are answered with the nearest player.
        public static int Nearest(Vector3 p)
        {
            int best = 0; float d = float.MaxValue;
            for (int s = 0; s < Max; s++)
            {
                if (!IsAlive(s)) continue;
                var b = Body(s); if (b == null) continue;
                float e = (b.transform.position - p).sqrMagnitude;
                if (e < d) { d = e; best = s; }
            }
            return best;
        }

        static readonly int[] _auto = { -1, -1, -1, -1 };
        public static void KeepColor(int slot) { if (Plugin.Colors[slot].Value < 0) _auto[slot] = Color(slot); }
        public static void FreeColor(int slot) { _auto[slot] = -1; }

        // -1 = first color nobody else has.
        public static int Color(int slot)
        {
            int c = Plugin.Colors[slot].Value; if (c >= 0) return c;
            // Once somebody is in, their color stays, whatever the others change to.
            if (_auto[slot] >= 0) return _auto[slot];
            var taken = new HashSet<int> { Palette.P1Index };
            for (int s = 1; s < Max; s++) if (s != slot) { if (Plugin.Colors[s].Value >= 0) taken.Add(Plugin.Colors[s].Value); else if (_auto[s] >= 0) taken.Add(_auto[s]); else if (s < slot) taken.Add(Color(s)); }
            for (c = 0; taken.Contains(c); c++) { }
            return Palette.Count > 0 ? c % Palette.Count : c;
        }
        // The next color in that direction that nobody else in the game has.
        public static int NextColor(int slot, int by)
        {
            int n = Mathf.Max(1, Palette.Count), c = Color(slot);
            var taken = new HashSet<int>(Enumerable.Range(0, Max).Where(s => s != slot && (s == 0 || G[s].In)).Select(s => s == 0 ? Palette.P1Index : Color(s)));
            for (int i = 0; i < n; i++) { c = ((c + by) % n + n) % n; if (!taken.Contains(c)) break; }
            return c;
        }
        public static void ApplyColors() { foreach (var g in Guests) g.ApplyColor(); }

        // Every update/collision callback on these objects runs with their owner as the local player.
        public static void Own(GameObject root, int slot)
        {
            var pre = new HarmonyMethod(typeof(Crew), "Before");
            var fin = new HarmonyMethod(typeof(Crew), "After");
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                _owner[mb.GetInstanceID()] = slot;
                if (mb.GetType().Assembly != typeof(VehicleController).Assembly) continue;
                foreach (var m in mb.GetType().GetMethods(AccessTools.all))
                {
                    if (m.DeclaringType != mb.GetType() || m.IsAbstract || m.IsStatic || m.IsGenericMethod) continue;
                    if (!(m.Name.StartsWith("OnUpdate") || m.Name.StartsWith("OnCollision") || m.Name.StartsWith("OnTrigger")
                        || m.Name.StartsWith("LocalPlayer") || m.Name.StartsWith("Request") || m.Name.StartsWith("UserCode_"))) continue;
                    if (!_patched.Add(m)) continue;
                    // These two copy player 1's saved look onto the local player every frame.
                    bool look = (mb is PlayerColorManagerNetwork || mb is PlayerCostumeManagerNetwork) && m.Name == "OnUpdatePresentationEarly";
                    Plugin.Harmony.Patch(m, look ? new HarmonyMethod(typeof(Crew), "OnlyP1") : pre, null, null, look ? null : fin, null);
                }
            }
        }

        static void Before(MonoBehaviour __instance, out bool __state)
        {
            int s = SlotOf(__instance); __state = s > 0;
            if (__state) Ctx.Push(s);
        }
        static bool OnlyP1(MonoBehaviour __instance) { return SlotOf(__instance) == 0; }
        static void After(bool __state) { if (__state) Ctx.Pop(); }
    }

    // One extra player: a second/third/fourth player prefab on the host's connection.
    class Guest
    {
        static readonly MethodInfo SetLocal = AccessTools.PropertySetter(typeof(NetworkIdentity), "isLocalPlayer");
        public readonly int Slot;
        public GameObject Go;
        public Entity Entity;
        // Their parked forklift, while in the lobby.
        public LobbyPlayer Spot { get; private set; }
        public bool Wanted;
        bool _started;
        int _age;
        // Already greeted, so moving on from the lobby is not announced again.
        bool _known;
        void Greet() { if (!_known) SplitUi.I.Toast(Name + " joined!"); _known = true; }

        public Guest(int slot) { Slot = slot; }

        public bool Alive { get { return Go != null && _started; } }
        public bool Parked { get { return Spot != null; } }
        public bool In { get { return Alive || Parked; } }
        public GameObject Shape { get { return Go != null ? Go : Spot == null ? null : Spot.gameObject; } }
        public float LeaveHeld { get; private set; }
        float _heldFrom;
        public string Name { get { var n = Plugin.Names[Slot].Value; return string.IsNullOrEmpty(n) ? "Player " + (Slot + 1) : n; } }

        public void Join() { Wanted = true; if (Lobby.Here) Park(); else Spawn(); }
        public void Forget() { Wanted = false; _known = false; Crew.FreeColor(Slot); }
        public void Leave() { Forget(); Unpark(); Despawn(); SplitUi.I.Toast(Name + " left"); Difficulty.Changed(); }

        public void ApplyColor()
        {
            var c = Shape == null ? null : Shape.GetComponentInChildren<PlayerColorManagerNetwork>(true); if (c == null) return;
            var p = AccessTools.Property(typeof(PlayerColorManagerNetwork), "NetworkactivePlayerColorIndex");
            p.SetValue(c, Convert.ChangeType(Crew.Color(Slot), p.PropertyType), null);
        }

        public void ApplyName()
        {
            var t = Shape == null ? null : Shape.GetComponentInChildren<NamePlateHandler>(true); if (t == null) return;
            // Otherwise the game would fill in the account's name, which is player 1's.
            AccessTools.Field(typeof(NamePlateHandler), "nameSet").SetValue(t, true);
            t.NetworknameText = Name;
        }

        // The lobby's next free forklift drives in, just as when somebody joins online.
        void Park()
        {
            if (Parked || !Lobby.Open) return;
            var s = Lobby.Spot(Slot); if (s == null || s.hasPlayerAssigned) return;
            Spot = s; Together.Forget(Slot); Crew.KeepColor(Slot);
            ApplyColor(); ApplyName(); Hats.Wear(s.gameObject, Slot);
            s.ServerPlayerAssigned();
            var vo = NetworkAggroManagerBase<VoiceOverManager>.ManagerExists() ? NetworkAggroManagerBase<VoiceOverManager>.instance : null;
            if (vo != null) vo.ServerPlayLobbyPlayerJoined();
            Greet();
            Plugin.Log.LogInfo(Name + " parked in the lobby");
        }

        void Unpark()
        {
            var s = Spot; if (s != null) Honk(false); Spot = null; Together.Forget(Slot); if (s == null) return;
            var t = s.GetComponentInChildren<NamePlateHandler>(true); if (t != null) { t.NetworknameText = ""; t.Networkproceeding = false; }
            if (NetworkServer.active) s.ServerPlayerUnassigned();
        }

        public void Tick()
        {
            var pad = Pads.Of[Slot];
            // Counted in real time: the game's clock can lag behind on a busy computer.
            bool held = In && pad != null && pad.startButton.isPressed && pad.selectButton.isPressed;
            if (!held) _heldFrom = 0; else if (_heldFrom == 0) _heldFrom = Time.realtimeSinceStartup;
            LeaveHeld = held ? Time.realtimeSinceStartup - _heldFrom : 0f;
            if (pad != null)
            {
                if (LeaveHeld > 1f) Leave();
                else if (!In && !Wanted && pad.startButton.wasPressedThisFrame && !pad.selectButton.isPressed && !SplitUi.I.IsOpen && Pads.MayJoin(pad)) { Crew.Join(Slot); return; }
                // Joined in the lobby.
                else if (Wanted && Go == null && Crew.CanSpawn() && AggroInputManager.input.Game.enabled) Spawn();
                else if (Wanted && !In && Lobby.MayPark(Slot)) Park();
            }
            if (Go != null && !_started) Starting();
            if (Go == null && _started) Gone();
            Horn(); Start(pad);
        }

        // Start pauses. Together with Select it means "I am leaving", so wait a moment to see whether that comes too.
        float _startAt;
        void Start(Gamepad pad)
        {
            if (pad == null || !In || pad.selectButton.isPressed) { _startAt = 0; return; }
            if (pad.startButton.wasPressedThisFrame && Pause.MayOpen) _startAt = Time.unscaledTime;
            if (_startAt == 0 || (pad.startButton.isPressed && Time.unscaledTime - _startAt < .15f)) return;
            _startAt = 0; Pause.Open(pad);
        }

        // In the parking lot the game only listens to player 1's horn; the others' forklifts there are just for show.
        void Horn()
        {
            var input = Pads.Input(Slot); if (input == null) return;
            var beep = input.Lobby.Beep; bool can = Parked && Pads.Of[Slot] != null;
            if (can != beep.enabled) { if (can) { Pads.CopyRebinds(Slot); beep.Enable(); } else beep.Disable(); }
            if (Parked) Honk(can && !SplitUi.I.IsOpen && beep.IsPressed());
        }

        void Honk(bool on)
        {
            var p = Spot == null ? null : Spot.GetComponentInChildren<PingController>(true);
            if (p != null && p.Networkbeeping != on) p.Networkbeeping = on;
        }

        public void Spawn()
        {
            if (Go != null || !Crew.CanSpawn()) return;
            Go = (GameObject)AccessTools.Method(typeof(AggroNetworkManager), "ServerGetSpawnedPlayer").Invoke(null, null);
            PlaceNearP1();
            var nid = Go.GetComponent<NetworkIdentity>();
            // The game auto-spawns network objects as they are created, without an owner.
            if (nid.netId == 0) NetworkServer.Spawn(Go, NetworkServer.localConnection);
            else nid.AssignClientAuthority(NetworkServer.localConnection);
            _age = 0; _started = false;
            Plugin.Log.LogInfo(Name + " spawned at " + Go.transform.position);
        }

        // The game's spawn helper always answers "break room", even in the middle of a shift.
        // Use the free spawn marker closest to player 1, which is in whatever room player 1 is in.
        void PlaceNearP1()
        {
            var p1 = NetworkClient.localPlayer.transform.position;
            var others = Enumerable.Range(0, Crew.Max).Where(s => s != Slot).Select(s => Crew.Body(s)).Where(b => b != null).Select(b => b.transform.position).ToArray();
            var spot = UnityEngine.Object.FindObjectsOfType<PlayerPosition>().Select(p => p.transform)
                .Where(t => others.All(o => Flat(t.position - o) > 2f)).OrderBy(t => Flat(t.position - p1)).FirstOrDefault();
            if (spot == null) return;
            var pos = new Vector3(spot.position.x, 0f, spot.position.z);
            Go.transform.SetPositionAndRotation(pos, spot.rotation);
            var rb = Go.GetComponent<Rigidbody>();
            rb.position = pos; rb.rotation = spot.rotation;
        }

        public static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        void Starting()
        {
            var id = Go.GetComponent<NetworkIdentity>();
            SetLocal.Invoke(id, new object[] { true });
            if (++_age < 3 || !id.isClient || !id.isOwned)
            {
                if (_age == 300) Plugin.Log.LogError(Name + " never became active: isClient=" + id.isClient + " isOwned=" + id.isOwned);
                return;
            }
            // Joined, but the controller went away before the forklift was ready.
            if (Pads.Of[Slot] == null) return;
            Entity = Go.GetComponent<EntityBehaviour>().entity;
            Pads.CopyRebinds(Slot);
            Crew.Own(Go, Slot);
            _started = true;
            Ctx.Push(Slot);
            try
            {
                foreach (var nb in Go.GetComponentsInChildren<NetworkBehaviour>(true))
                {
                    if (nb is PlayerColorManagerNetwork || nb is PlayerCostumeManagerNetwork) continue;
                    try { nb.OnStartLocalPlayer(); } catch (Exception e) { Plugin.Log.LogError(nb.GetType().Name + ": " + e); }
                }
            }
            finally { Ctx.Pop(); }
            Crew.KeepColor(Slot); ApplyColor(); ApplyName(); Hats.Wear(Go, Slot);
            // The game teleports every new player once; until then its physics stays inactive.
            Go.GetComponent<NetworkTransformBase>().ServerTeleport(Go.transform.position, Go.transform.rotation);
            CorePatches.PutPhoneAway();
            View.On(Slot);
            Hud.On(Slot);
            Greet();
            Difficulty.Changed();
            Plugin.Log.LogInfo(Name + " active: isOwned=" + id.isOwned + " isLocal=" + id.isLocalPlayer);
        }

        public void Teleport(Vector3 at, Quaternion facing)
        {
            Go.GetComponent<NetworkTransformBase>().ServerTeleport(new Vector3(at.x, 0f, at.z), facing);
            var rb = Go.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            Ctx.Push(Slot);
            try { Go.GetComponentInChildren<PlayerStress>(true).RequestClearStress(); } finally { Ctx.Pop(); }
            View.Snap(Slot);
        }

        public void Despawn()
        {
            var go = Go; Go = null; Gone();
            if (go != null && NetworkServer.active) NetworkServer.Destroy(go);
        }

        void Gone() { _started = false; Together.Forget(Slot); Hud.Off(Slot); View.Off(Slot); Crew.Disown(Slot); }
    }
}
