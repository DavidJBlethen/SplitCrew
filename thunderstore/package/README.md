# SplitCrew

<p align="center"><img src="https://raw.githubusercontent.com/DavidJBlethen/SplitCrew/main/thunderstore/images/banner.png" alt="SplitCrew: couch co-op for Crashout Crew, 2 to 4 players on one PC" width="900"></p>

Local splitscreen for **two, three or four players** in one copy of Crashout Crew. Choose **Offline Play**, and anyone with a controller can press **Start** to join. Everyone gets their own forklift and their own view.

> **Early version.** Two players has been played for real, with a keyboard and one controller and with two controllers. Three and four players have so far only been tested with simulated controllers. Please report what breaks.

<p align="center"><img src="https://raw.githubusercontent.com/DavidJBlethen/SplitCrew/main/thunderstore/images/four-players.jpg" alt="Four players, each with their own view, stress bar and turbo meter" width="900"></p>

## What you get

- **2, 3 or 4 views** on one screen. Two and three players can split side by side or top and bottom; four players get a grid.
- **Separate readouts:** each player has their own stress bar, turbo meter, hazard icons, order arrows, labels and shop card.
- **A shared lobby:** everyone parks in the parking lot, picks a hat and color at the same time, and clocks in for themselves.
- **Everyone counts:** a shift starts when everybody is in the Start Shift area, everybody votes on safety violations, and everybody is on the final report.
- **Name tags** over the other forklifts, with names you can choose.
- **Keyboard and controllers:** player 1 can use the keyboard and mouse, so three people need only two controllers.
- **Drop in and out** in the parking lot or during a game.
- **Anyone can pause**, and every controller works in the pause menu.
- **Difficulty** follows the number of players, using the game's own rules.
- **Playing alone** stays a normal offline game with one full view.

## Pictures

**Two players, side by side**

<p align="center"><img src="https://raw.githubusercontent.com/DavidJBlethen/SplitCrew/main/thunderstore/images/two-side-by-side.jpg" alt="Two players side by side" width="800"></p>

**Two players, top and bottom**

<p align="center"><img src="https://raw.githubusercontent.com/DavidJBlethen/SplitCrew/main/thunderstore/images/two-top-bottom.jpg" alt="Two players top and bottom" width="800"></p>

**Three players**

<p align="center"><img src="https://raw.githubusercontent.com/DavidJBlethen/SplitCrew/main/thunderstore/images/three-players.jpg" alt="Three players: one half and two quarters" width="800"></p>

## How to play

1. Connect your controllers and start the game.
2. Choose **Offline Play**. Whatever you choose it with, the keyboard and mouse or a controller, is what player 1 plays with.
3. Everyone else presses **Start** on their controller, in the parking lot or later during the game.
4. Pick your looks, then clock in. The game starts once everybody who joined has.

### In the parking lot

<p align="center"><img src="https://raw.githubusercontent.com/DavidJBlethen/SplitCrew/main/thunderstore/images/parking-lot.jpg" alt="Four forklifts in the parking lot, each with a card for hat and color" width="800"></p>

Player 1 uses the normal menu. Everybody else has a small card over their own forklift:

| Action | Controller |
|---|---|
| Join | **Start** |
| Change hat | **Left / Right** |
| Change color | **Up / Down** |
| Clock in | **A** |
| Change something after all | **B** |
| Honk | **Y** |
| Open the menu | **Start** once you've joined |

Everyone can wear the hats you have unlocked. Each player's hat, color and name are remembered.

### During a game

| Action | How |
|---|---|
| Join | Press **Start** on a free controller |
| Pause | **Start** once you've joined |
| Leave | Hold **Select + Start** |
| Honk | **Y** |
| Splitscreen settings | **Splitscreen** in the pause menu, or **F9** |
| Switch player 1 between keyboard and controller | **F8** |

### Playing alone

- If you choose Offline Play with the mouse and then play with a controller, that controller becomes player 1's after you've driven with it for a moment. Until then its **Start** button joins as player 2. If that happens by accident, hold **Select + Start** to undo it.
- If you have two controllers connected, only the one you started with drives. The other one is free for a second player.

If the game doesn't see a controller, start it through Steam and turn on Steam Input for it (Properties → Controller).

## Saves and achievements

- Splitscreen uses your **normal save**. Contracts, hats and everything else you earn together stay unlocked when you play alone or online.
- Achievements and stats count for player 1's Steam account. What the other players do themselves, such as their own crash-outs, doesn't count.
- The other players' hats, colors and names are kept in the mod's settings, not in your save.
- It's a good idea to copy your save before using any mod. It's in `%USERPROFILE%\AppData\LocalLow\Aggro Crab\CrashoutCrew\saves`.

## Good to know

- The vote on safety violations has to be unanimous, like online. Player 1 closes the final report for everybody.
- A player whose controller is disconnected isn't waited for.
- The TipTap phone stays in its pocket while others are playing, because it fills the whole screen and its videos have sound. It works as usual when you play alone.
- Splitscreen works in Offline Play only. Hosted and joined games and the tutorial are unchanged, and you can't mix splitscreen and online players.
- Don't use it together with other splitscreen mods such as CouchCrew. It hasn't been tested with mods that change the player limit.
- More views need more graphics power. On an RTX 4070 laptop at 1080p, one player ran at about 148 fps, two at 119, three at 89 and four at 69.
- While the screen is split, the mod keeps the picture rate steady, for example at 120, 80 or 60 per second on a 240 Hz screen. That looks smoother than a higher rate that jumps around. It only does so while the game's V-Sync option is on.
- The game's automatic crash reports are off while the mod is installed, so mod problems don't end up with the developers.
- Made for game version 1.3.7. A game update may break it.

## Settings

Most settings can be changed in the game. Two are only in `BepInEx/config/local.splitcrew.cfg`:

- `NameTags = false` turns the name tags off.
- `SteadyPictures = false` shows as many pictures per second as possible instead of a steady rate.

## Reporting a problem

Open an issue [on GitHub](https://github.com/DavidJBlethen/SplitCrew/issues). Say how many people were playing and whose view it was in, and include `BepInEx/LogOutput.log`. The source code is there too.

## Credits

The code of this mod was written with AI (Claude, by Anthropic). Not affiliated with Aggro Crab.
