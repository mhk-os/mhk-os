# How mods load

A mod goes through these steps on its way from your project into a race.

```mermaid
flowchart LR
  A[Mod project] -->|build| B[.mhkmod files]
  B -->|install| C[Mods folder]
  C -->|start or reload| D[Content registry]
  D --> E[Menus and races]
```

## The build

The build turns a content pack into Unity asset bundles, 1 set per platform:

| File | Content |
| --- | --- |
| `<id>.mhkmod` | The pack with its definitions and everything they use |
| `<id>.scenes.mhkmod` | The track scenes |
| `Assets/` | Textures and sounds as normal files. Builds made by GitHub have this folder on desktop systems. |

The build also writes the commit, the [API level](compatibility.md), the Unity version and the platform into the pack.

## Where the game looks

The game searches these places in this order and takes the first copy of a pack id:

1. Folders passed with the `-mods` option on the command line
2. The player's Mods folder, which Open Mod Folder opens
3. The mods that come with the game

In the Mods folder, a mod can be a folder or a zip. A single `.mhkmod` file works too.

## Ids and load order

Everything has an id that starts with the id of its pack, such as `mhk2.kart6`. The game keeps 1 definition for each id.

If 2 mods define the same id, the mod higher in the player's list wins. To give the yellow kart a new look, make a Kart definition with the id `mhk2.kart6`. All drivers and tracks that refer to it use yours.

A new mod starts at the position given by its Load Order. Players can drag it elsewhere.

## References to other mods

A field can point to content of another mod. In your project you pick a placeholder, which contains only the id and the name. The game puts in the real content by its id when it loads the mods. If the other mod is missing, the field stays empty.

The SDK has placeholders for the 4 Moorhuhn Kart mods. To make them for your own mod, select its pack and choose `MHK > Modding > Export References of Selected Packs`.

## Reactions

Status effects can follow one of the game's reactions, such as Slip or Blast. An effect only stores the fields it changes. When a later SDK improves the reaction, your effect gets the improvement with your next build.

## Textures and sounds

The game knows each texture and sound by a virtual path, which is the pack id followed by the path in the pack. [Asset packs](../asset-packs/index.md) replace files by this path. The game takes a file from the first place that has it:

1. An asset pack that is turned on
2. The `Assets` folder of the mod
3. The bundle of the mod
