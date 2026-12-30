# OldPricks Launcher

Source code of the launcher for the OldPricks SCUM server. Version 0.15.

## What it does

- Finds Steam and your SCUM folder.
- Downloads the mods from the releases of this GitHub repository and checks every file by SHA-256. Only `.pak`, `.sig` and `.txt` files are accepted.
- Keeps the mods in `SCUM\OldPricks_Mods`. PLAY moves them into the game (`Paks\~mods`) and starts SCUM through Steam with the options `-fileopenlog -nobattleye` (modded game files do not work with BattlEye). After the game they are moved back.
- Deletes older versions of our own mod packs after an update.
- If it finds other mods, it asks you to remove them before you play. They are not deleted, they are moved to `SCUM\Removed_Mods`.
- Reads the news, the background picture and the server address from this repository, and asks the game server for its status.

It does not need administrator rights.

## Build it yourself

You need only Windows. The compiler is part of the .NET Framework. Open PowerShell in this folder and run:

```
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The result is `OldPricks_Launcher\OldPricks_Launcher.exe`. The checksum of your own build is always different from ours, because the compiler writes the time and a random number into every file.

## Our file

Version 0.15, SHA-256:

```
EA20B1043B34E608E7053BF9A58BC8B3232D60E179C299A8F62F87C7FD791E54
```

The finished launcher is published only on our Discord.