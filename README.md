# Granny Gets Angry

A MelonLoader mod for **Granny** that makes Granny temporarily faster and turns her eyes red when an item is dropped.

## Features

- **Drop detection** – monitors the game's drop and inventory-related methods to detect when an item is dropped.
- **Temporary speed boost** – Granny's detected movement-speed values are multiplied by **1.5×**.
- **Red eyes** – detected eye materials are changed to red while the effect is active.
- **Five-second effect** – the boost lasts **5 seconds** after a drop is detected.
- **Timer refresh** – another detected drop while the effect is active refreshes the five-second timer.
- **Automatic restoration** – the mod restores the captured speed values and eye colors when the effect ends.

## Installation

1. Install **MelonLoader** for the game.
2. Download `GrannyGetsAngry.dll` from the repository's **Releases** section.
3. Place `GrannyGetsAngry.dll` in the game's `Mods` folder.
4. Launch the game.

## Version

**0.3.1**

## Source code

The C# source is included in the repository root as `GrannyGetsAngry.cs`.

The supplied source archive does not include a `.csproj` or build configuration, so this repository does not currently provide a one-click source build setup. The included DLL is the supplied prebuilt binary and has been copied without modification.

## Notes

The mod uses Harmony patches and runtime reflection to locate the game's drop/inventory methods and Granny's movement-speed and eye-material members. Actual detection depends on the names and structure exposed by the installed game version.

