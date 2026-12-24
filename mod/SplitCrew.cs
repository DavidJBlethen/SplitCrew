// SplitCrew: splitscreen for up to four players inside one copy of Crashout Crew.
//
// How it works
//  * Every extra player is another player prefab owned by the host connection and flagged as "local",
//    so the game's own isLocalPlayer checks run its driving, grabbing, tools and stress.
//  * The game keeps one global set of input actions and one "local player" lookup. While one of
//    an extra player's own components is running, both are switched to that player (Ctx.Push / Ctx.Pop).
//  * World objects that ask "is the local player near me?" are answered with the nearest player.
//  * Things the online game asks each person (ready, votes, results) are asked of every extra player too.
//  * Crew.cs has the players and controllers, Views.cs the cameras and readouts,
//    Lobby.cs and Cards.cs the lobby, votes, results and name tags, SplitUi.cs the menus.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Aggro.Core;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.Rendering.Universal;

[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyMetadata("AI_Assisted_Creation", "The code of this mod was written with Claude (Anthropic).")]

namespace SplitCrew
{
    [BepInPlugin("local.splitcrew", "SplitCrew", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static Plugin Instance;
        internal static Harmony Harmony;
        internal static ConfigEntry<bool> Stacked, NameTags, Steady;
        // Decided anew each time Offline Play is chosen, so not kept in the settings file.
        internal class Now<T> { public T Value; }
        // Player 1 uses keyboard and mouse. While nobody else is in, that only decides who Start belongs to.
        internal static readonly Now<bool> P1Keyboard = new Now<bool>();
        // Moves everyone along by this many controllers, to change who has which.
        internal static readonly Now<int> Turn = new Now<int>();
        internal static readonly ConfigEntry<int>[] Colors = new ConfigEntry<int>[Crew.Max];
        internal static readonly ConfigEntry<string>[] Hats = new ConfigEntry<string>[Crew.Max], Names = new ConfigEntry<string>[Crew.Max];

        void Awake()
        {
            Instance = this;
            Log = Logger;
            Stacked = Config.Bind("View", "Stacked", false, "false = side by side, true = player 1 on top");
            NameTags = Config.Bind("View", "NameTags", true, "Show the other players' names over their forklifts");
            Steady = Config.Bind("View", "SteadyPictures", true, "While the screen is split, show every picture equally long instead of as many as possible. Only with V-Sync on");
            for (int s = 1; s < Crew.Max; s++)
            {
                string who = "Player" + (s + 1);
                Colors[s] = Config.Bind(who, "ColorIndex", s == 1 ? 3 : -1, "Forklift color index for player " + (s + 1) + " (-1 = any color nobody else has)");
                Hats[s] = Config.Bind(who, "Hat", "", "Hat of player " + (s + 1) + "; chosen in the lobby");
                Names[s] = Config.Bind(who, "Name", "", "Name of player " + (s + 1) + " (empty = \"Player " + (s + 1) + "\")");
            }
            Harmony = new Harmony("local.splitcrew");
            // First, because nothing else does anything outside Offline Play.
            Session.Apply();
            // Mod bugs are not the developer's problem: send no crash reports from a modded game.
            UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions = false;
            CorePatches.Apply();
            Floaters.Apply();
            ShopCards.Apply();
            Haze.Apply();
            Rumble.Apply();
            Difficulty.Apply();
            Lobby.Apply();
            Together.Apply();
            Pause.Apply();
            gameObject.hideFlags = HideFlags.HideAndDontSave;
            gameObject.AddComponent<SplitUi>();
            Log.LogInfo("SplitCrew ready. Press Start on a free controller in Offline Play to join, hold Select+Start to leave.");
#if TEST
            if (Environment.GetEnvironmentVariable("SPLITCREW_TEST") == "1") gameObject.AddComponent<SelfTest>();
#endif
        }

        void Update()
        {
            try { Lobby.Tick(); Pads.Tick(); Crew.Tick(); Pace.Tick(); }
            catch (Exception e) { Log.LogError(e); }
        }
    }

    // Everything here belongs to Offline Play. It uses the player's normal save, like the game itself; hosting, joining
    // and the tutorial are left alone.
    static class Session
    {
#if TEST
        // Self-tests never touch the normal save or Steam's achievements: they have a stand-in and a list.
        static string _dir;
        public static readonly List<string> Told = new List<string>();
#endif
        // The game that is about to start is an offline one.
        static bool _next;
        public static bool Active { get; private set; }

        public static void Apply()
        {
#if TEST
            if (Environment.GetEnvironmentVariable("SPLITCREW_TEST") == "1")
            {
                Directory.CreateDirectory(_dir = Path.Combine(Paths.GameRootPath, "splitcrew-saves" + Environment.GetEnvironmentVariable("SPLITCREW_PART")));
                foreach (var n in new[] { "GetFilePath", "GetBackupFilePath" }) Plugin.Harmony.Patch(CorePatches.Must(typeof(SaveManager), n), null, new HarmonyMethod(typeof(Session), "Redirect"));
            }
#endif
            foreach (var m in typeof(Platform).GetMethods(AccessTools.all).Where(x => x.DeclaringType == typeof(Platform)))
                if (m.Name == "SetStat" || m.Name == "AddStat" || m.Name == "UnlockAchievement"
#if TEST
                    || m.Name == "FlushStatsAndAchievements" || m.Name == "ResetStatsAndAchievements"
#endif
                    ) Plugin.Harmony.Patch(m, new HarmonyMethod(typeof(Session), "Counts"));
            Plugin.Harmony.Patch(CorePatches.Must(typeof(Title), "OnSinglePlayer"), new HarmonyMethod(typeof(Session), "Offline"));
            // Every game starts in GameCo and every way out of one leads through the title's StartCo.
            Plugin.Harmony.Patch(CorePatches.Must(typeof(GameManager), "GameCo"), new HarmonyMethod(typeof(Session), "GameStarts"));
            Plugin.Harmony.Patch(CorePatches.Must(typeof(Title), "StartCo"), new HarmonyMethod(typeof(Session), "TitleStarts"));
        }

        static void Offline() { _next = true; Pads.Launched(); }
        static void GameStarts() { Active = _next; _next = false; }
        static void TitleStarts() { Active = _next = false; Crew.Forget(); }

#if TEST
        static void Redirect(ref string __result) { __result = Path.Combine(_dir, Path.GetFileName(__result)); }
#endif

        // Achievements and stats belong to player 1's account: what the others do themselves does not count, just as online.
        static bool Counts(MethodBase __originalMethod)
        {
#if TEST
            if (_dir != null) { Told.Add(__originalMethod.Name + " P" + (Ctx.Cur + 1)); return false; }
#endif
            return Ctx.Cur == 0;
        }
    }

    // The stress haze is driven by two global shader values. Remember each player's values and
    // set the right ones just before each camera draws, so haze shows only on the stressed half.
    static class Haze
    {
        static readonly int Stress = Shader.PropertyToID("_stressEffect");
        static readonly int Crash = (int)AccessTools.Field(typeof(PlayerStressVisual), "CrashingOut").GetValue(null);
        static readonly float[] _s = new float[Crew.Max], _c = new float[Crew.Max];

        public static void Apply()
        {
            Plugin.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerStressVisual), "OnUpdatePresentation"), null, new HarmonyMethod(typeof(Haze), "Remember"));
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Begin;
            // "Local player got stressed" is broadcast to everyone; only the stressed player should flash.
            Plugin.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerStressVisual), "OnLocalPlayerStressAdded"), new HarmonyMethod(typeof(Haze), "OnlyMine"));
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(PlayerStress)).Where(x => x.Name == "LocalPlayerAddStress"))
                Plugin.Harmony.Patch(m, new HarmonyMethod(typeof(Haze), "Added"));
        }

        // The broadcast arrives a little later, so note whose stress it was when it is added.
        static readonly int[] _flash = new int[] { -1, -1, -1, -1 };
        // Called every tick for decay too; only a real hit (positive, with its flag set) broadcasts.
        static void Added(PlayerStress __instance, float __0, bool __1) { if (__0 > 0f && __1) _flash[Crew.SlotOf(__instance)] = Time.frameCount + 3; }

        static bool OnlyMine(PlayerStressVisual __instance)
        {
            int i = Crew.SlotOf(__instance);
            bool mine = Time.frameCount <= _flash[i];
            _flash[i] = -1;
            return mine;
        }

        static void Remember(PlayerStressVisual __instance)
        {
            if (!__instance.isLocalPlayer) return;
            int i = Crew.SlotOf(__instance);
            _s[i] = Shader.GetGlobalFloat(Stress); _c[i] = Shader.GetGlobalFloat(Crash);
        }

        static void Begin(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
        {
            if (!Crew.AnyAlive) return;
            int i = View.SlotOf(cam);
            Shader.SetGlobalFloat(Stress, _s[i]); Shader.SetGlobalFloat(Crash, _c[i]);
        }
    }

    // Sends rumble caused by an extra player to that player's controller, using the game's own strength setting.
    static class Rumble
    {
        static readonly float[] _low = new float[Crew.Max], _high = new float[Crew.Max], _until = new float[Crew.Max];
        static readonly bool[] _on = new bool[Crew.Max];

        public static void Apply()
        {
            Plugin.Harmony.Patch(AccessTools.Method(typeof(AggroInputManager), "Vibrate", new[] { typeof(float), typeof(float), typeof(float) }), new HarmonyMethod(typeof(Rumble), "Timed"));
            Plugin.Harmony.Patch(AccessTools.Method(typeof(AggroInputManager), "VibrateForFrame", new[] { typeof(float), typeof(float) }), new HarmonyMethod(typeof(Rumble), "Frame"));
        }

        static bool Timed(float __0, float __1, float __2) { return Add(__0, __1, __2); }
        static bool Frame(float __0, float __1) { return Add(__0, __1, 0.05f); }

        static bool Add(float low, float high, float secs)
        {
            int s = Ctx.Cur; if (s == 0) return true;
            bool live = Time.unscaledTime < _until[s];
            _low[s] = live ? Mathf.Max(_low[s], low) : low; _high[s] = live ? Mathf.Max(_high[s], high) : high;
            _until[s] = Mathf.Max(_until[s], Time.unscaledTime + secs);
            return false;
        }

        public static void Tick()
        {
            for (int s = 1; s < Crew.Max; s++)
            {
                var pad = Pads.Of[s]; if (pad == null) { _on[s] = false; continue; }
                bool on = Crew.G[s].Alive && Time.unscaledTime < _until[s];
                if (on)
                {
                    var f = AggroSettings.GetSetting<FloatSetting>((int)AccessTools.Field(typeof(AggroInputManager), "SETTINGS_CONTROLLERSHAKE").GetValue(null));
                    float k = f == null ? 1f : f.value;
                    pad.SetMotorSpeeds(Mathf.Clamp01(_low[s] * k), Mathf.Clamp01(_high[s] * k));
                }
                else if (_on[s]) pad.SetMotorSpeeds(0, 0);
                _on[s] = on;
            }
        }
    }

    static class CorePatches
    {
        static bool _again;

        public static void Apply()
        {
            Pre(typeof(GameUtil), "TryGetLocalPlayer", "LocalPlayer");
            Pre(typeof(AggroInputManager), "Update", "KeepP1Current");
            Post(typeof(AggroInputManager), "Update", "AfterInput");
            Pre(typeof(AggroInputManager), "ChangeMode", "KeepKeyboard");
            Post(typeof(AggroNetworkManager), "SpawnPlayers", "Spawned");
            Pre(typeof(AggroNetworkManager), "RemoveCurrentLocalPlayers", "Removing");
            Post(typeof(CameraController), "OnUpdatePresentation", "Camera"); Pre(typeof(CameraController), "OnUpdatePresentation", "CameraBefore");
            Post(typeof(PhysicsUpdateSystem), "OnUpdateSystem", "Physics");
            Post(typeof(RadialForce), "OnUpdateSimulationEarly", "Radial");
            Post(typeof(GameUtil), "ServerTeleportPlayers", "Teleported");
            Post(typeof(GameUtil), "LocalPlayerResetState", "ResetState");
            Pre(typeof(TipTapPhoneVisual), "OpenTipTap", "PhoneStaysAway");
            Nearest(typeof(Bees), "OnUpdateSimulation");
            Nearest(typeof(Booststrip), "OnUpdateSimulation");
            Nearest(typeof(BoxRoboVacuum), "OnUpdateSimulationEarly");
            Nearest(typeof(Cactus), "OnUpdateSimulation");
            var dmenu = typeof(VehicleController).Assembly.GetTypes().FirstOrDefault(t => t.Name == "DMenuSelector");
            if (dmenu != null) Nearest(dmenu, "OnUpdatePresentation");
            Nearest(typeof(TutorialTrigger), "OnUpdateSimulation");
        }

        public static MethodInfo Must(Type t, string n)
        {
            var m = AccessTools.DeclaredMethod(t, n);
            if (m == null) throw new MissingMethodException(t.Name, n);
            return m;
        }

        static MethodInfo Find(Type t, string n)
        {
            var m = AccessTools.DeclaredMethod(t, n);
            if (m == null) Plugin.Log.LogWarning("Not found, skipped: " + t.Name + "." + n);
            return m;
        }
        static void Pre(Type t, string n, string p) { var m = Find(t, n); if (m != null) Plugin.Harmony.Patch(m, new HarmonyMethod(typeof(CorePatches), p)); }
        static void Post(Type t, string n, string p) { var m = Find(t, n); if (m != null) Plugin.Harmony.Patch(m, null, new HarmonyMethod(typeof(CorePatches), p)); }
        static void Nearest(Type t, string n)
        {
            var m = Find(t, n);
            if (m != null) Plugin.Harmony.Patch(m, new HarmonyMethod(typeof(CorePatches), "NearBefore"), null, null, new HarmonyMethod(typeof(CorePatches), "NearAfter"), null);
        }

        static bool LocalPlayer(ref Entity __0, ref bool __result)
        {
            int s = Ctx.Cur; if (s == 0 || !Crew.G[s].Alive) return true;
            __0 = Crew.G[s].Entity; __result = true;
            return false;
        }

        // The game follows whichever pad was touched last; pin that to player 1.
        static void KeepP1Current() { if (Pads.Divided && Pads.P1 != null && Gamepad.current != Pads.P1) Pads.P1.MakeCurrent(); }
        public static readonly InputMode KeyboardMode = Enum.GetValues(typeof(InputMode)).Cast<InputMode>().First(v => v != Ctx.PadMode && v.ToString() != "None");
        // In keyboard mode, another player's controller must not flip player 1 to controller controls.
        static bool KeepKeyboard(InputMode __0) { return !Plugin.P1Keyboard.Value || !Pads.Divided || __0 == KeyboardMode; }
        // The game silences all rumble at the end of its input update, so the others' goes after it.
        static void AfterInput() { Rumble.Tick(); }
        static void Spawned() { Crew.OnPlayersSpawned(); }
        static void Removing() { Crew.Removing(); }
        static void Camera() { View.Follow(); }
        static void CameraBefore() { View.Before(); }

        // The game pins only the local player to the floor plane; do the same for the others.
        static void Physics()
        {
            foreach (var g in Crew.Guests)
            {
                if (!g.Alive) continue;
                var rb = g.Go.GetComponent<Rigidbody>();
                if (rb != null) rb.MovePosition(new Vector3(rb.position.x, 0f, rb.position.z));
            }
        }

        static void Radial(RadialForce __instance)
        {
            if (_again) return;
            foreach (var g in Crew.Guests)
            {
                if (!g.Alive) continue;
                _again = true; Ctx.Push(g.Slot);
                try { AccessTools.DeclaredMethod(typeof(RadialForce), "OnUpdateSimulationEarly").Invoke(__instance, null); }
                finally { Ctx.Pop(); _again = false; }
            }
        }

        // The phone fills the whole screen and its videos have sound, so it is only for playing alone.
        static bool PhoneStaysAway() { return !Crew.AnyAlive; }
        public static void PutPhoneAway() { var p = AggroManagerBase<TipTapPhoneVisual>.instance; if (p != null) p.CloseTipTap(); }

        static void Teleported() { Crew.Teleport((IList<Transform>)AccessTools.Field(typeof(GameUtil), "_transforms").GetValue(null)); }

        static void ResetState()
        {
            if (_again) return;
            foreach (var g in Crew.Guests)
            {
                if (!g.Alive) continue;
                _again = true; Ctx.Push(g.Slot);
                try { AccessTools.Method(typeof(GameUtil), "LocalPlayerResetState").Invoke(null, null); }
                finally { Ctx.Pop(); _again = false; }
            }
        }

        static void NearBefore(MonoBehaviour __instance, out bool __state)
        {
            __state = false;
            if (!Crew.AnyAlive || NetworkClient.localPlayer == null) return;
            int s = Crew.Nearest(__instance.transform.position);
            __state = s > 0;
            if (__state) Ctx.Push(s);
        }
        static void NearAfter(bool __state) { if (__state) Ctx.Pop(); }
    }
}
