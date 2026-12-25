# Your first asset pack

On this page you replace the sand and the title song of Moorhuhn Kart 2.

## Create the pack

1. In the game, open `Mods > Asset Packs` and choose Open Asset Pack Folder.
2. Create a folder `my-pack` in it.
3. Create a text file `pack.json` in `my-pack`:

    ```json
    {
      "id": "my-pack",
      "title": "My Pack",
      "description": "A new title song and brighter sand.",
      "author": "Your name",
      "menuMusic": []
    }
    ```

4. If you want a picture in the list, add a square `icon.png`.

The `id` can contain lowercase letters, digits, dots, hyphens and underscores. Keep it the same in later versions.

## Find the file you want to replace

The game's mods keep their textures and sounds as normal files. In the game, open Mods and choose Open Mod Folder. Then open the `Assets` folder of a mod, such as `mhk2/Assets/mhk2`.

A mod without an `Assets` folder keeps its files packed. You can still replace them. Their paths are the same as in the project of the mod, for example on its GitHub page.

## Replace it

1. Copy the file and its folders into the `Assets` folder of your pack:

    | Original in the Mods folder | Copy |
    | --- | --- |
    | `mhk2/Assets/mhk2/Music/mhk2_title.ogg` | `my-pack/Assets/mhk2/Music/mhk2_title.ogg` |
    | `mhk2/Assets/mhk2/Tracks/mhk2_island/Textures/sand1.png` | `my-pack/Assets/mhk2/Tracks/mhk2_island/Textures/sand1.png` |

2. Edit the copy, or put your own file in its place under the same name.
3. In the game, choose Reload in the Mods screen.

The new file can have another format of the same kind. An MP3 can replace an OGG, and a JPG can replace a PNG.

## Tips for textures

- Keep the proportions. A larger picture of the same shape works without other changes.
- Keep the layout. Each part of the picture belongs to a certain place on the model.
- Use PNG if the original has transparent parts.
- Road and wall textures repeat, so the left edge has to continue at the right edge.

## Add music to the menu

A song in a `Music` folder that replaces nothing is added to the music player. To play it in the main menu too, list its path without `Assets`:

```json
"menuMusic": ["my-pack/Music/my_song.ogg"]
```

The file is then in `my-pack/Assets/my-pack/Music/my_song.ogg`.

Next, you can [publish the pack](publish.md).
