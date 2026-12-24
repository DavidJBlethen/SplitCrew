<p align="center"><img src="thunderstore/images/banner.png" alt="SplitCrew: couch co-op for Crashout Crew, 2 to 4 players on one PC" width="900"></p>

# SplitCrew

Local splitscreen for **two, three or four players** in one copy of Crashout Crew. Choose **Offline Play**, and anyone with a controller can press **Start** to join.

**[What it does, how to play and what to know](thunderstore/package/README.md)** · **[Report a problem](https://github.com/DavidJBlethen/SplitCrew/issues)**

<p align="center"><img src="thunderstore/images/four-players.jpg" alt="Four players, each with their own view, stress bar and turbo meter" width="900"></p>

> **Early version.** Two players has been played for real. Three and four players have so far only been tested with simulated controllers.

## How it works

The game already supports online crews. SplitCrew adds the extra local players as normal players of the same offline game, so difficulty, votes and the final report use the game's own rules. Everything is drawn by one running copy of the game, with one camera per player.

| Folder | What's in it |
|---|---|
| [`mod/`](mod) | The source code (C#, BepInEx 5 and Harmony). Files called `SelfTest…` are only part of the test version. |
| [`thunderstore/`](thunderstore) | The Thunderstore page, icon and pictures |

## Building it yourself

You need Windows and Crashout Crew with [BepInEx 5](https://thunderstore.io/c/crashout-crew/p/BepInEx/BepInExPack/) installed. The scripts use the C# compiler that comes with Windows and the game's own files, which aren't included here. Run them in PowerShell:

```powershell
# Build the mod into the game
.\mod\build.ps1 -Game 'C:\Program Files (x86)\Steam\steamapps\common\CrashoutCrew' -Release

# Make the zip for Thunderstore
.\thunderstore\pack.ps1 -Game 'C:\Program Files (x86)\Steam\steamapps\common\CrashoutCrew'
```

### Self-tests

The test version plays the game by itself with simulated controllers and its own saves. Use a **separate copy** of the game for it:

```powershell
.\mod\build.ps1 -Game 'C:\Games\CrashoutCrew-Test'
.\mod\test.ps1 -Game 'C:\Games\CrashoutCrew-Test' -Runs 'Z:2,F:3'
```

`Z:2,F:3` means part Z with two players and part F with three. The other parts are listed in the `Start` method of [`SelfTest.cs`](mod/SelfTest.cs).

## License

The code is under the [MIT license](LICENSE). Crashout Crew and its characters, which appear in the pictures, belong to Aggro Crab.

## Credits

The code of this mod was written with AI (Claude, by Anthropic). Not affiliated with Aggro Crab.
