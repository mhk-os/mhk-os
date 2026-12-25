# Test the mod

You can try your mod in the game without publishing it.

## Build and install it

1. Select the `FirstMod` asset in the Project window.
2. Choose `MHK > Modding > Build and Install Selected Packs`. The first build takes about a minute.
3. If the build stops with an error, read the red messages in the Console. They name the asset with the problem.

Unity builds the mod and puts it into the game's Mods folder.

## Play it

1. Start the game and open Mods. If the game was already running, choose Reload.
2. Check that First Mod is in the list and turned on.
3. Start a single race with Cubebot on Checker Oval.

![Cubebot in the driver selection](../../img/game/driver.webp)

![Checker Oval in the track selection](../../img/game/track.webp)

## Check these things

- Computer drivers finish a lap without getting stuck. If they cut a corner, move the racing line or make it narrower there.
- The driver sits in the seat. If not, change Seat Offset in its definition.
- The mine drops behind the kart and lies on the road.
- A kart that falls off the track comes back.

After each change, build and install the mod again and choose Reload in the game.

## Build it for others

Select the `FirstMod` asset and choose `MHK > Modding > Build Selected Packs as Mods for All Platforms`. Unity builds the mod for each system whose Build Support module is installed. You can add modules in Unity Hub. You find the results in `Builds/Mods` in your project:

```text
Builds/Mods/
  StandaloneWindows64/firstmod/
  StandaloneOSX/firstmod/
  StandaloneLinux64/firstmod/
  Android/firstmod/
```

A friend can put the `firstmod` folder for their system into their Mods folder. Open Mod Folder in the game shows where it is. A zip of the folder works too.

If you want players to find your mod in the game and get updates, [publish it](publish.md).
