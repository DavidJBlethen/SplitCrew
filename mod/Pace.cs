// Even motion while the screen is split.
// Several views take longer to draw than one screen refresh on a fast screen (240 a second), so some pictures stayed up for one
// refresh and others for two or three, and everything seemed to jitter. Here every picture stays up for the same number of
// refreshes, and the game's clock moves on by exactly that much each time.
using System;
using UnityEngine;

namespace SplitCrew
{
    static class Pace
    {
        // Refreshes per picture; 0 = the game's own way.
        public static int Every { get; private set; }
        // Never slower than this for the sake of evenness.
        const double Least = 58;
        // What the game's own options asked for.
        static int _game;
        static bool _gaveUp;
        // How many players the pace was found for, and what held.
        static int _for, _held = 1;
        static double _last, _owed, _from, _tried; static int _shown, _late; static float _longest;

        static double Refresh { get { return Screen.currentResolution.refreshRateRatio.value; } }

        public static void Tick()
        {
            double now = Time.realtimeSinceStartupAsDouble, real = now - _last; _last = now;
            double hz = Refresh; int n = View.Split ? View.Slots.Count : 0;
            // The player changed V-Sync in the options meanwhile: that counts.
            if (Every > 0 && QualitySettings.vSyncCount != Every) { Every = 0; Time.captureDeltaTime = 0; }
            // Without V-Sync the picture rate is the player's own choice.
            if (n < 2 || !Plugin.Steady.Value || !(hz > Least) || hz > 1000 || (Every == 0 && QualitySettings.vSyncCount == 0)) { Off(); return; }
            if (n != _for) { _for = n; _held = 1; _gaveUp = false; _tried = now; Off(); }
            if (Every == 0)
            {
                // The split comes back after every report. Now and then that is the moment to see whether a quicker pace works
                // again, for example because the laptop is plugged in by now.
                if (now - _tried > 180) { _tried = now; if (_gaveUp) _gaveUp = false; else _held = Mathf.Max(1, _held - 1); }
                if (_gaveUp) return;
                _game = QualitySettings.vSyncCount; Set(Mathf.Max(_game, _held), now); return;
            }
            Watch(now, real, hz);
            if (Every > 0) Clock(real, 1 / hz);
        }

        static void Set(int every, double now)
        {
            QualitySettings.vSyncCount = Every = _held = every; _owed = 0; _late = 0; Fresh(now);
            Plugin.Log.LogInfo("Picture rate: every " + every + " refresh(es) of " + Refresh.ToString("F0") + " Hz for " + _for + " players");
        }
        static void Fresh(double now) { _from = now; _shown = 0; _longest = 0; }

        // Not keeping up for a while: more refreshes per picture, as many as it takes, as long as that is still quick enough.
        static void Watch(double now, double real, double hz)
        {
            _shown++; _longest = Mathf.Max(_longest, (float)real);
            double secs = now - _from; if (secs < 1) return;
            double rate = _shown / secs; bool hitch = _longest > .15f, late = rate < .93 * hz / Every; Fresh(now);
            if (hitch) return;
            _late = late ? _late + 1 : 0; if (_late < 2) return;
            int most = Math.Min(4, (int)(hz / Least)), next = Math.Min(most, Math.Max(Every + 1, (int)Math.Ceiling(hz / rate - .05)));
            if (next > Every) { Set(next, now); return; }
            // Even the slowest pace is too much. Then as many pictures as possible look best, which is what the game does.
            if (_late < 4) return;
            Plugin.Log.LogInfo("Picture rate: left to the game, this computer needs longer than " + Every + " refresh(es)"); Off(); _gaveUp = true;
        }

        // The game clock follows the pictures instead of the moment each one happened to be started. What is left over is
        // made up for in whole refreshes, so that it always stays within two of them of real time.
        static void Clock(double real, double refresh)
        {
            // A hitch counts in full with the next picture, up to the longest step the game allows.
            if (real > .1) { _owed = 0; Time.captureDeltaTime = (float)Math.Min(real, Time.maximumDeltaTime); return; }
            double step = Every * refresh; _owed += real;
            double off = (_owed - step) / refresh;
            if (off > 1.5) step += Math.Floor(off) * refresh; else if (off < -1.5) step = Math.Max(refresh / 2, step - refresh);
            _owed -= step; Time.captureDeltaTime = (float)step;
        }

        static void Off()
        {
            if (Every == 0) return;
            QualitySettings.vSyncCount = _game; Every = 0; Time.captureDeltaTime = 0;
        }
    }
}
