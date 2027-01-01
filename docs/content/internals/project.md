# Work on the game

This page is for people who want to change the game or the SDK. You don't need it to make mods.

## Repositories

| Repository | Content |
| --- | --- |
| [mh-os](https://github.com/moorhuhn-os/mh-os) | The game, the SDK and these docs |
| [mod-template](https://github.com/moorhuhn-os/mod-template) | Starting point for mods |
| [asset-pack-template](https://github.com/moorhuhn-os/asset-pack-template) | Starting point for asset packs |
| [mhk2-mod](https://github.com/moorhuhn-os/mhk2-mod), [mhk3-mod](https://github.com/moorhuhn-os/mhk3-mod), [mhke-mod](https://github.com/moorhuhn-os/mhke-mod), [mhkt-mod](https://github.com/moorhuhn-os/mhkt-mod) | The original games as mods |
| [tincan-mod](https://github.com/moorhuhn-os/tincan-mod), [more-tracks-mod](https://github.com/moorhuhn-os/more-tracks-mod) | More mods by the team |

Clone them into the same folder. The mods find the SDK in the `mh-os` folder next to them.

## Folders in the game

| Folder | Content |
| --- | --- |
| `Assets/MHK` | Menus and settings of the game |
| `Packages/org.mhos.sdk/Runtime` | The code that runs in the game. Mods use its definitions and components. |
| `Packages/org.mhos.sdk/Editor` | The MHK menu with the mod build and the track tools |
| `Packages/org.mhos.sdk/Prefabs` | Item boxes, weather and other parts for mods |
| `docs` | These pages |

The game has little content of its own. The original games are mods that it loads like any other.

## Run the game with your mods

Open the game project in Unity and press Play. To load built mods, choose `MHK > Modding > Dev Mods Folders > Add Folder...` and pick the `Builds/Mods` folder of a mod.

## Add a part for modders

A component shows up for modders and in the [reference](../reference/powerups.md) if it has an `AddComponentMenu` attribute that starts with `MHK/`. Definitions need `CreateAssetMenu` in the same way.

1. Give the class a `<summary>` that says what it does.
2. Give each field a `Tooltip` with its unit. The reference uses this text.
3. Raise `ApiLevel`, as described in [Compatibility](compatibility.md).

## Build the docs

```sh
pip install -r docs/requirements.txt
python docs/build.py
```

Then open `docs/site/index.html`. GitHub publishes the docs when they change on `main`, and again with every release and tag. The build also writes a Markdown copy of each page and `llms.txt` for [AI agents](../mods/ai-agents.md).

## Merge scenes with Git

Unity has a tool that merges scenes and prefabs. Turn it on once per copy of the repository:

```sh
git config merge.unityyamlmerge.driver 'sh "$(git rev-parse --show-toplevel)/Tools/git/unityyamlmerge.sh" merge -h -r --force --fallback none %O %B %A %A'
```
