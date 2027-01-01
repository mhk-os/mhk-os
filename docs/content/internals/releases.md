# Releases and Discover

The game installs mods and asset packs from GitHub releases. The templates create them for you. This page describes the format, in case you want to make a release another way.

## Mod release

A release needs `mod.json` and 1 zip per platform:

```json
{
  "packId": "firstmod",
  "title": "First Mod",
  "description": "A cube driver, a goo mine and a small oval.",
  "commit": "abcdef1",
  "sdkCommit": "1234567",
  "sdkBuild": 512,
  "sdkApi": 7,
  "targets": {
    "StandaloneWindows64": "firstmod-StandaloneWindows64-abcdef1.zip",
    "StandaloneOSX": "firstmod-StandaloneOSX-abcdef1.zip",
    "StandaloneLinux64": "firstmod-StandaloneLinux64-abcdef1.zip",
    "Android": "firstmod-Android-abcdef1.zip"
  }
}
```

Each zip contains the folder of the mod. The game compares `commit` with the installed copy to find updates. It takes the newest release whose `sdkApi` it knows and that has a zip for the player's system.

The template calls the workflow [`mod-release.yml`](https://github.com/moorhuhn-os/mh-os/blob/main/.github/workflows/mod-release.yml) from the game's repository. When the workflow improves, all mods get the change without an edit. It skips the build if neither the mod nor the SDK changed since the last release.

## Asset pack release

A release has exactly 1 zip with the pack. The `pack.json` can be attached next to it, so that the game can show the title before the download. The workflow is [`asset-pack-release.yml`](https://github.com/moorhuhn-os/mh-os/blob/main/.github/workflows/asset-pack-release.yml).

## Discover

The Discover section of the Mods screen searches GitHub for public repositories with the topic `mh-os-mod`. It reads the `mod.json` of the latest release for the title and description. A repository without a release isn't listed, and neither is an archived one. Featured mods are listed even without the topic.

## Featured and flagged mods

The game server has 2 text lists that the game downloads at the start:

| List | Address | A line contains |
| --- | --- | --- |
| Featured | `/mods/featured.txt` | `owner/name` |
| Flagged | `/mods/flagged.txt` | `owner/name label reason` |

The label is `harmful` or `inappropriate`. Featured mods are listed first. Flagged mods are listed last with a red label, and the game shows the reason and asks before it downloads them. Update All leaves them out.

The game keeps the last lists it got and uses them when the server can't be reached.

### For administrators

Run these commands on the server:

```sh
mhk-server admin mod list
mhk-server admin mod feature moorhuhn-os/tincan-mod
mhk-server admin mod unfeature moorhuhn-os/tincan-mod
mhk-server admin mod flag someone/bad-mod --label harmful --reason "Crashes the game."
mhk-server admin mod unflag someone/bad-mod
```

Players see the reason, so write a full sentence. The game's own mods are featured from the start.
