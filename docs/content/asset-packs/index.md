# Asset packs

An asset pack changes how the game looks and sounds. It replaces textures, sounds and music of the game or of a mod, much like a resource pack in Minecraft. You don't need Unity for it.

## What you can replace

| Kind | Formats |
| --- | --- |
| Textures | PNG, JPG |
| Sounds and music | OGG, WAV, MP3 |

Models and tracks stay the same. To change those, make a [mod](../mods/index.md).

An asset pack never affects a race. You can use it online even if nobody else has it.

## What a pack looks like

The [asset pack template](https://github.com/moorhuhn-os/asset-pack-template) gives you a folder like this:

```text
my-pack/
  pack.json
  icon.png
  Assets/
    mhk2/
      Music/
        mhk2_title.ogg
```

The files in `Assets` have the same path as the files they replace. The first folder is the id of the mod they belong to:

| Folder | Belongs to |
| --- | --- |
| `game` | The game itself |
| `mhk2` | Moorhuhn Kart 2 |
| `mhk3` | Moorhuhn Kart 3 |
| `mhke` | Moorhuhn Kart Extra |
| `mhkt` | Moorhuhn Kart Thunder |
| `tincan` | TINcan Race |

For any other mod, use its pack id.

## Several packs at once

Players can turn on several packs and sort them in `Mods > Asset Packs`. If 2 packs replace the same file, the upper one wins.

![The Asset Packs section](../img/game/packs.webp)

Next, [make your first pack](first-pack.md).
