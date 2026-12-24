// The game's pause menu, for everybody: anyone opens it with Start, and while it is up every controller works in it.
using System.Linq;
using System.Reflection;
using Aggro.Core;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SplitCrew
{
    static class Pause
    {
        static readonly FieldInfo Busy = AccessTools.Field(typeof(GameMenuUI), "_animating"), Last = AccessTools.Field(typeof(GameMenuUI), "_prevSelectedGameObject");
        static readonly MethodInfo SetOpen = AccessTools.PropertySetter(typeof(GameMenuUI), "isOpen");
        static int _top, _seen = -9, _leftScene = -1;
        static bool _opening;

        public static void Apply()
        {
            Plugin.Harmony.Patch(CorePatches.Must(typeof(AggroInputManager), "RemoveController"), null, new HarmonyMethod(typeof(Pause), "Closed"));
            Plugin.Harmony.Patch(CorePatches.Must(typeof(GameManager), "Next"), null, new HarmonyMethod(typeof(Pause), "Leaves"));
        }

        static GameMenuUI Menu { get { return Session.Active ? AggroManagerBase<GameMenuUI>.instance : null; } }
        // Also while the options or the splitscreen settings are open on top of it.
        public static bool Up { get { if (_opening) return true; var m = Menu; return m != null && AggroInputManager.IsControllerInStack(m); } }
        // Up, or closed a moment ago: the button that closed it must not do anything else.
        public static bool Near { get { return Up || Time.frameCount - _seen < 3; } }
        // On the way to another scene; the fade to black has begun or is about to.
        public static bool Leaving { get { return _leftScene == SceneManager.GetActiveScene().handle; } }
        static void Leaves() { _leftScene = SceneManager.GetActiveScene().handle; }

        // Whenever player 1 could pause, everybody can.
        public static bool MayOpen
        {
            get
            {
                var m = Menu; var i = AggroInputManager.input;
                return m != null && i != null && !Near && !Leaving && !SplitUi.I.IsOpen && !(bool)Busy.GetValue(m) && (i.Game.OpenGameMenu.enabled || i.Lobby.OpenGameMenu.enabled || i.ChoiceMenu.OpenGameMenu.enabled);
            }
        }

        public static void Open(Gamepad pad)
        {
            if (!MayOpen) return;
            var m = Menu; _opening = true;
            try
            {
                // As if that controller were player 1's; otherwise nothing in the menu is selected when player 1 is on the keyboard.
                Pads.MenuMoved(); pad.MakeCurrent();
                if (AggroInputManager.mode != Ctx.PadMode) AggroInputManager.ChangeMode(Ctx.PadMode);
                Last.SetValue(m, null); AggroInputManager.PushController(m); SetOpen.Invoke(null, new object[] { true });
            }
            finally { _opening = false; }
        }

        static void Closed(IInputController __0) { if (__0 is GameMenuUI && Session.Active) { _seen = Time.frameCount; Pads.MenuMoved(); } }

        public static void Tick()
        {
            var m = Menu; _top = m != null && AggroInputManager.HasControl(m) ? _top + 1 : 0;
            if (Up) _seen = Time.frameCount;
            // The game uses up the first button after a change between keyboard and controller, so whoever did not open the menu would have to press twice.
            if (_top < 3 || !Crew.AnyIn || (bool)Busy.GetValue(m)) return;
            var k = Keyboard.current;
            if ((k != null && k.escapeKey.wasPressedThisFrame) || Pads.Usable().Any(p => p.startButton.wasPressedThisFrame || p.buttonEast.wasPressedThisFrame)) m.Close();
        }
    }
}
