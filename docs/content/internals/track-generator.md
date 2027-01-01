# Track generator

The tracks of the [More Tracks mod](https://github.com/moorhuhn-os/more-tracks-mod) are made by scripts. You describe a track in a Python file, Blender builds the models from it, and a few editor snippets put the scene together in Unity. Don't edit the finished scene by hand, because the next run replaces it.

All paths and commands start from the root folder of the mod project.

## What you need

- Unity with the mod project open. The project already includes MCP for Unity, which runs the editor snippets.
- Blender, with `blender` available in your terminal.
- Python 3 with NumPy, SciPy, Pillow and soundfile.
- The Meshy CLI with a logged-in account, only for new generated props or images. They cost Meshy credits.

Some texture scripts draw signs with fonts that come with macOS. On another system, change the font path in the script first.

## Files of a track

Every track has a name such as `alpine_pass` and a 2-letter prefix such as `AL`. The names of its materials and models start with the prefix, so choose one that no other track uses.

| File | What you write in it |
| --- | --- |
| `Source/blender/trackgen/tracks/<track>.py` | The track module with the layout and decorations |
| `Source/blender/trackgen/tracks/<track>_*.py` | Optional helper modules, for example for buildings |
| `Source/textures/tracks/<track>.py` | The script that makes the track's textures |
| `Source/unity/recipes/<track>.json` | The recipe, which tells Unity what each material looks like |
| `Source/audio/<track>_*.py` | The scripts that make the track's sounds |

Tracks also share some files. Props are listed in `Source/blender/props.json` and music in `Source/music/suno/songs.json`. The variants, such as night and reverse, are in `Source/variants.json`.

### Track module

The module contains a subclass of `Track` and ends with `TRACK = <Class>()`. The class sets the layout with these specs from `Source/blender/trackgen/track.py`:

| Spec | What it describes |
| --- | --- |
| `RoadSpec` | The main loop or a shortcut, as points with a height and width |
| `JumpSpec` | A gap in the road with a ramp on each side |
| `CoverSpec` | A roofed stretch, such as a barn or a mine |
| `WaterSpec` | Water such as a river or lake, or a dry gully |
| `RailSpec` | A railway loop with its trains |

The other fields are explained in the same file. The `decorate()` method places props and plants. It also adds moving parts, trigger zones, sounds and effects.

The layout is drawn larger than the finished track. Positions and heights are halved on export. Road widths, jump gaps and the sizes of props are multiplied by 0.8. A road with a half width of 7.5 therefore ends up 12 m wide. Leave `scale` and `size` as they are.

### Recipe

A recipe gives each material a texture and flags. It can also set the collider shape of a prop:

```json
{
  "materials": {"Piste": ["mt_snow", "tint"]},
  "shapes": {"al_pine": "trunk"}
}
```

The key is the material name with or without the prefix. Common materials already have a recipe in `Source/unity/assets.cs.txt`, which also defines the flags.

## Build a track

Run the steps in this order. After a change, start again from the first step it affects and repeat the ones after it.

1. Write the track module.
2. Make the [props](#props), [textures](#textures), [music](#music) and [sounds](#sounds).
3. Build the models. The script also prints the triangle count of each model.

    ```sh
    blender -b --factory-startup -P Source/blender/trackgen/build.py -- . <track>
    ```

4. Write the recipe.
5. Print the `assets` snippet with the name and prefix of your track.

    ```sh
    Source/unity/compose.sh <track> <PREFIX> assets > /tmp/snippet.cs
    ```

6. Run the printed code with the `execute_code` tool of MCP for Unity, with `safety_checks` turned off. If the result contains `no recipe for`, add the missing recipes and run it again.
7. Print and run `flipbooks`, `scene` and `extras` the same way. Skip `flipbooks` if the track has no animated textures. Read the result of `scene`, which lists missing prefabs and problems with the racing line.
8. Add the track to `Source/variants.json` and run this line with `execute_code`. It updates every track in the file. To update one track, pass a copy of the file with only that entry.

    ```csharp
    return MHK.Editor.Tracks.CoreVariantSetup.Run("Source/variants.json");
    ```

9. Open the track scene and choose `MHK > Lighting > Bake Open Track Scenes`.
10. Print and run `preview` and `shots`. Check the pictures in `/tmp/tvshots/<track>`.
11. For a new track, add it to a cup in `Source/unity/cup.cs.txt`, then print and run `cup`.
12. Select `Packages/org.mhos.mod.moretracks/MoreTracks.asset` and choose `MHK > Modding > Build Selected Packs as Mods`.

!!! warning
    `scene` starts from an empty scene. Run `extras` and bake the lighting again each time you use it.

## Scripts

| Script | What it does |
| --- | --- |
| `Source/meshy/pipeline.py` | Generates and downloads the images and prop models from Meshy |
| `Source/blender/optimize_props.py` | Reduces props to their triangle budget and exports them to the track |
| `Source/blender/render_bands.py` | Renders rows of trees for distant forests |
| `Source/textures/process_textures.py` | Makes the textures, skies and animated textures |
| `Source/blender/trackgen/build.py` | Writes the FBX models and `<track>_layout.json`, which the snippets read |
| `Source/music/loop_points.py` | Finds good places to loop a song |
| `Source/music/songs.py` | Cuts the loop and sets its loudness |
| `Source/unity/compose.sh` | Prints one of the snippets below for your track |

The snippets are in `Source/unity` and end in `.cs.txt`.

| Snippet | What it does |
| --- | --- |
| `assets` | Sets up the textures and creates the materials and prop prefabs |
| `flipbooks` | Connects the animated textures to their materials |
| `scene` | Creates the scene from the models and layout, and adds the track to the mod |
| `extras` | Adds moving parts, zones, sounds, effects and lighting settings |
| `preview` | Renders the preview picture for the menu |
| `shots` | Renders pictures of the track for you to check |
| `cup` | Creates the cups and adds them to the mod |

## Props

Small objects come from Meshy. Large buildings and moving machines are built in the track's Python modules.

1. Add the prop to `items` in `Source/meshy/spec.json` with its `kind`, `prompt` and `polycount`.
2. Run `python3 Source/meshy/pipeline.py`. It remembers finished tasks in `Source/meshy/state.json`, so another run doesn't pay for them again.
3. Check the model in `Source/meshy/models` for missing faces.
4. Add the prop to `Source/blender/props.json` with its `triangles`, `height`, `texture` size and `track`. You can mend missing faces with `repairs`.
5. Export it. Name your props at the end, or the script exports all of them.

    ```sh
    blender -b --factory-startup -P Source/blender/optimize_props.py -- Source/blender/props.json Source/meshy/models . <prop>
    ```

Export props before you build the track. The generator reads their sizes from `Source/blender/report.json` to keep them off the road.

## Textures

Source images come from `Source/textures/generated` or from Meshy. If you add a generated image, save its prompt in `prompts.json` in the same folder.

The track's texture script needs a function `make(img, bands, out)` that writes the finished files to `out`. Helpers for tiling and skies are in `Source/textures/texlib.py`. Save solid textures as JPEG and textures with transparency as PNG.

To animate a texture, add its material to `LOOPS` in `Source/textures/flipbooks.py`. Then run the texture step, which also makes the animations:

```sh
python3 Source/textures/process_textures.py . <track>
```

Use `shared` as the track name for textures that several tracks use.

## Music

The songs are instrumental tracks made with Suno.

1. Save the lossless song as `Source/music/suno/<track>.flac`.
2. Add it to `songs.json` in that folder with its prompt and clip ID.
3. Run `python3 Source/music/loop_points.py <track> <downbeats>`. The downbeats are the times in seconds at which bars start.
4. Copy the best start and end time to `cut` in `songs.json`.
5. Run `python3 Source/music/songs.py <track>`. It writes the finished loop to the mod's `Music` folder.

## Sounds

Sounds are calculated in Python, so there are no recordings. Use the helpers in `Source/audio/sfx.py` and end your script with `finish()`, which sets the loudness and writes an Ogg file to the mod. Run it with `python3 Source/audio/<script>.py`. Then add the sound to the layout in `decorate()`.

## Triangle budget

On the Low graphics preset, a frame may have at most 500,000 triangles, shadows included. Only what the camera draws counts, so a whole track can have more.

Most existing tracks stay within these numbers:

| Part | Triangles |
| --- | --- |
| Terrain and roads | 50,000 to 140,000 |
| Details | 20,000 to 120,000 |
| Barriers | 8,000 to 30,000 |
| Plants | up to 60,000 |
| Mountains | 19,000 to 27,000 |
| All props together | up to 450,000 |

If a view is too heavy, lower the `triangles` of the props you use most. You can hide small props in the distance with `cullBelow` in the recipe. `renderDistance` in the module's `unity` settings sets where fog hides the scenery.

## Keep it drivable

Distances in this section are metres in the game.

- Keep the surface free of steps. The generator brings a shortcut's `RoadSpec` to the height of the main road where they meet. Check these places anyway.
- Merge shortcuts at a gentle angle. Computer drivers get stuck at sharp ones.
- Make jump gaps 7 to 8 m long, which is a `gap` of about 9 to 10 in `JumpSpec`. Slower karts fall into longer gaps. Leave a long straight before and after the jump.
- Set `drop` of a `JumpSpec` above all ground under the gap. Computer drivers only recognise a jump if they find a fall zone or a drop of more than 6 m there. Otherwise they brake at the edge.
- In `open_zones` there are no barriers. Set how far from the road karts may drive before they are reset.
- Leave a free lane past every moving hazard. Set `aiAvoids` on it so that computer drivers steer around it.
- Narrow the racing line with `line_widths` where karts must stay in a lane, for example between trees.

Then race every variant with computer drivers and look for places where karts stop or respawn.
