# Included mods

The team makes 6 mods for the game. The pages in this section are for people who want to change one of them or want to know why something in it works the way it does.

| Mod | Pack id | Content |
| --- | --- | --- |
| [Moorhuhn Kart 2](mhk2.md) | `mhk2` | 8 tracks, 7 drivers, 7 karts and 12 powerups |
| [Moorhuhn Kart 3](mhk3.md) | `mhk3` | 8 tracks, 3 drivers, 8 karts and 7 powerups |
| [Moorhuhn Kart Extra](mhke.md) | `mhke` | 10 tracks, 5 karts and 7 powerups |
| [Moorhuhn Kart Thunder](mhkt.md) | `mhkt` | 12 tracks, 6 karts and 6 powerups |
| [TINcan Race](tincan.md) | `tincan` | 8 tracks, 7 drivers and 13 powerups |
| [More Tracks](more-tracks.md) | `moretracks` | 16 tracks |

The content of a mod is in `Packages/org.mhos.mod.<pack id>` of its [repository](../internals/project.md#repositories). Paths on these pages start there.

The mods use each other's content. A driver of Moorhuhn Kart 2 can have a kart from Thunder, for example. [How mods load](../internals/loading.md#references-to-other-mods) explains what happens when the other mod is missing.

## Loudness

All songs have a loudness of -16 LUFS, also the ones for the menu and the results. LUFS is a unit for how loud a sound seems to people. The only exception is the song of The Junction in More Tracks, a quiet drone at -22 LUFS. The menu theme in the [music asset pack](https://github.com/moorhuhn-os/music-asset-pack) follows the same rule.

Sound effects are not set one by one, because some are meant to be louder than others. All effects from the same original game are turned down by the same amount until the games match. Moorhuhn Kart 2 is the quietest, so its effects stay as they are.

| Effects from | Change |
| --- | --- |
| Moorhuhn Kart 2 | None |
| Moorhuhn Kart Extra | About -2.5 dB |
| Moorhuhn Kart 3 | -2.9 dB |
| Moorhuhn Kart Thunder | About -3 dB |
| TINcan Race | -5.1 dB |

If you add an effect from one of these games, use the value of the game it comes from, even if you put it into another mod. Keep the peaks of all files below 0 dBFS, or they crackle.

Change the loudness in the sound file. The tracks play their music with a Music Volume of 0.7, and the volume fields of the powerups are set to fit the files.

## Track variants

[Track variants](../mods/variants.md) explains how options such as night and rain work. All 6 mods store them in the same places:

| What | Where |
| --- | --- |
| Overlay definitions | `Tracks/<track>/Variants/<pack id>.<track>.<option>.asset` |
| Overlay scenes | `Tracks/<track>/<track>.<option>.unity`, next to the track scene |
| Cover map | `Tracks/<track>/<track>.cover.asset`, on tracks with rain or snow |
| Skies | `Tracks/<track>/Textures/Sky`, one texture for each mix of weather and time of day |

If the track scene already looks like an option, the option has a definition without a scene. A track that is dark by default therefore has a `day` scene and no `night` scene.

These are the effects of the options:

| Option | Effect |
| --- | --- |
| Night | Less light from the sun and the sky. The karts turn their headlights on, unless No Headlights is on in the definition. |
| Rain | Rain with thunder. Ground without a roof is wet and has 80% of its grip. |
| Snow | Snowfall. Ground without a roof has 85% of its grip. |
| Sandstorm | Thick fog with dust and blowing sand. The grip stays the same. |
| Reverse | The track is driven the other way round. If there is a `reverse` scene, it turns the arrows of the speed pads. |

The cover map tells the game where a roof keeps the ground dry. Bake it again after you add or move a roof. There is no menu command for it. Open the track scene and run this line with the `execute_code` tool of MCP for Unity or from your own editor script:

```csharp
return MHK.Editor.Tracks.TrackCoverMapBaker.Bake(
    UnityEngine.SceneManagement.SceneManager.GetActiveScene(),
    "Packages/org.mhos.mod.<pack id>/Tracks/<track>/<track>.cover.asset").name;
```

## Racing paths

The racing paths are [Track Path](../reference/track.md#track-path) components in the track scenes. The main path is a loop. Each alternative route is a path of its own with a name such as `Route 1`.

Keep to these rules when you edit one:

- Straight parts have few nodes. Bends, ramps, checkpoints and the places where a route joins have more.
- The width covers the part of the road that karts should drive on. It leaves out squares and side streets next to it.
- A route starts and ends in the middle of the main path, and nothing stands in its entrance.

The paths of More Tracks come from the [track generator](../internals/track-generator.md), so change them there.

## Engine of the karts

The engine of every kart is an object of its own with the name `Engine`. The Engine field of the [Kart Model](../reference/karts-and-cosmetics.md#kart-model) component points to it. The game shakes it while the kart runs and changes its size with the engine class:

| Class | Size of the engine |
| --- | --- |
| 50cc | 56% |
| 100cc | 75% |
| 150cc | 100% |
| 200cc and 250cc | 130% |

In Moorhuhn Kart 2 the object hangs on a bone of the kart's skeleton. In the other mods it is `Chassis/Engine`. If you replace a kart model, separate the engine from the body in your 3D program and put its origin where it is mounted.

Moorhuhn Kart Extra has a model for each kart. The colours of the other mods are variants of one prefab with other materials, so a new model for the first kart changes all of them.

## Special item boxes

Special boxes are instances of the SDK's `SpecialItemBox` prefab. They give drivers their own Special Powerup. If that powerup isn't available in the race, the driver gets a random one.

Computer drivers with a free slot make a longer detour for a special box than for a normal one. If they already hold a normal item, they still go for a special box, but they leave it alone when they hold their special.
