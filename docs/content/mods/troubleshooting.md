# Troubleshooting

Here are the problems that modders run into most often and how to solve them.

## In Unity

### The Console says that it can't find `org.mhkose.sdk`

The mod looks for the SDK in a folder called `mhk-os` next to its own folder. Check the name and the place of that folder.

### My materials are pink, or they look wrong in the game

Set the Shader of the material to `MHK > Lit`. The game doesn't include most of Unity's own shaders.

### The build stops with an error

Read the first red message in the Console. Click it to select the asset with the problem.

### I updated the SDK and now something behaves differently

Choose `MHK > SDK > Apply Project Settings`. It copies the game's physics and graphics settings into your project.

To update the SDK, close Unity and run this next to your mod:

```sh
git -C mhk-os pull
```

## In the game

### My mod isn't in the list

Choose Open Mod Folder in the Mods screen and check that your mod's folder or zip is there. It must contain a `.mhkmod` file for your system.

### The game says the mod needs a newer game, or was made for an older one

The mod and the game have different [API levels](../internals/compatibility.md). Update the game, or update the SDK and build the mod again.

### My new driver or track doesn't show up

Check that it is in the Content list of your content pack and that Hidden is off. The SDK adds new definitions to the list by itself, but only when they are in the same folder as the pack or below it.

### A computer driver gets stuck

Select the racing line and choose `Validate track`. Then check that nothing stands in the way within the width of the line.

### An online race doesn't start

All players need the same version of every mod in the room. If you changed item boxes, bake the online ids again and rebuild the mod.

## Read the log

The game writes problems with mods to its log. Search for lines that start with `[Mods]`. Problems with downloads start with `[ModSources]` and problems with asset packs with `[Assets]`.

| System | File |
| --- | --- |
| Windows | `%USERPROFILE%\AppData\LocalLow\MHK Open Source\Moorhuhn Kart OSE\Player.log` |
| macOS | `~/Library/Logs/MHK Open Source/Moorhuhn Kart OSE/Player.log` |
| Linux | `~/.config/unity3d/MHK Open Source/Moorhuhn Kart OSE/Player.log` |
