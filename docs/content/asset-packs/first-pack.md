# Your first asset pack

On this page you replace the sand and the title song of Moorhuhn Kart 2.

## Download the template

The [asset pack template](https://github.com/moorhuhn-os/asset-pack-template) has all the files a pack needs. You can also publish it on GitHub later without extra work.

1. Download [the template as a zip](https://github.com/moorhuhn-os/asset-pack-template/archive/refs/heads/main.zip) and extract it.
2. In the game, open `Mods > Asset Packs` and choose Open Asset Pack Folder.
3. Move the extracted folder there. It is the one that contains `pack.json`.
4. Rename the folder to `my-pack`.

## Name your pack

1. Open `pack.json` in a text editor and fill in your own values:

    ```json
    {
      "id": "my-pack",
      "title": "My Pack",
      "description": "A new title song and brighter sand.",
      "author": "Your name",
      "menuMusic": []
    }
    ```

2. Replace `icon.png` with a square picture of your own. Players see it in the list.
3. In the game, choose Reload in the Mods screen. Your pack is now under Asset Packs.

The `id` can contain lowercase letters, digits, dots, hyphens and underscores. Choose one that no other pack uses, and keep it the same in later versions.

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
