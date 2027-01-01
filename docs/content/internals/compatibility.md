# Compatibility

## API level

The SDK has an API level, a whole number that the build writes into each mod. The game loads a mod if it knows the level.

| Mod was built with | What happens |
| --- | --- |
| A level the game knows | The mod loads |
| A newer level | The game asks the player to update the game |
| A level that is too old | The game says that the mod needs an update |

The current level is 7. Mods built with level 7 keep working when the level goes up, unless an update has to break them. The [release page](https://github.com/moorhuhn-os/mh-os/releases) says when that happens. You then update the SDK and build the mod again.

People who work on the SDK find both numbers in [`ModSdk.cs`](https://github.com/moorhuhn-os/mh-os/blob/main/Packages/org.mhos.sdk/Runtime/Modding/ModSdk.cs):

- Raise `ApiLevel` when mods get a new component or field. Older games then don't load mods that need it.
- Raise `OldestApiLevel` only when a change breaks mods that are already built.

A new default value, a renamed field without `FormerlySerializedAs` or a removed component breaks mods.

## Unity version

Mods must be built with the same Unity version as the game, 6000.6.4f1. The game still loads mods from other versions and writes a warning to its log, but shaders and models can break.

## Online races

Players can race together when they agree on the content of the race. The game compares these for each mod that adds drivers, karts, powerups, effects or tracks:

| Value | Where you set it |
| --- | --- |
| Pack id | The content pack |
| Gameplay Version | The content pack |
| Gameplay Dependencies | The content pack |

Raise Gameplay Version when a change affects a race, such as a faster kart or a moved wall. Leave it alone for new textures or sounds, so that players with different builds can still race together.

Add a pack to Gameplay Dependencies if your mod can't race without it.

Mods that only add [cosmetics](../mods/cosmetics.md) are never compared.

Item boxes need the same numbers on every computer. `MHK > Tracks > Bake Online IDs in Active Scene` writes them into the scene.

## Records and ghosts

Tracks and karts have a Content Version, and so do overlays. Raise it when a change affects lap times. Old records and ghosts then no longer count for the new version.
