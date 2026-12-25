# Publish the mod

You publish mods on GitHub. Each time you upload (push) a change, GitHub builds the mod for all systems and makes a release. The game downloads your mod from there.

Only publish models, sounds and music that you are allowed to share. Check the pack id once more too. It has to stay the same from now on.

## Create the repository

You need a [GitHub account](https://github.com/signup) and the [GitHub CLI](https://cli.github.com). Open a terminal in your mod's folder and sign in:

```sh
gh auth login
```

Choose GitHub.com and HTTPS, answer Yes when it asks to authenticate Git, and sign in with the browser. Then create a public repository called `first-mod` and connect your folder to it:

```sh
git remote remove origin
gh repo create first-mod --public --source . --remote origin
```

## Add your Unity license

GitHub starts Unity to build the mod, and Unity needs a license for that. The free Personal license works.

1. In Unity Hub, open `Preferences > Licenses`, choose Add and then `Get a free personal license`. This creates a license file:

    | System | File |
    | --- | --- |
    | Windows | `C:\ProgramData\Unity\Unity_lic.ulf` |
    | macOS | `/Library/Application Support/Unity/Unity_lic.ulf` |
    | Linux | `~/.local/share/unity3d/Unity/Unity_lic.ulf` |

    The folder can be hidden. Paste the path into the address bar on Windows, or into `Go > Go to Folder` in the Finder on macOS.

2. On GitHub, open your repository and go to `Settings > Secrets and variables > Actions`.
3. Choose `New repository secret` and add these 3 secrets:

    | Name | Value |
    | --- | --- |
    | `UNITY_LICENSE` | The whole content of the license file |
    | `UNITY_EMAIL` | The email address of your Unity account |
    | `UNITY_PASSWORD` | The password of your Unity account. If you sign in with Google or Apple, set a password in your Unity account first. |

GitHub never shows the secrets again after you save them. GameCI, the tool that runs Unity on GitHub, explains the license in [its guide](https://game.ci/docs/github/activation).

## Release it

```sh
git add .
git commit -m "First version"
git push -u origin main
```

If Git asks who you are, run the 2 commands it shows with your name and email address. Then run the last 2 commands above again.

Open the Actions tab of your repository to watch the build. The first one is slow, because Unity imports everything again. When it is done, the mod is under Releases.

Players can now open Mods in the game, paste `github.com/YOUR_NAME/first-mod` and choose Add, then Download and Apply.

For an update, commit and push again. The game tells players about it. If the change affects races, raise Gameplay Version in the content pack first. [Compatibility](../../internals/compatibility.md) explains when.

## Show up in Discover

1. On the main page of your repository, choose the gear next to About.
2. Add the topic `mhk-os-mod` and save.

The game searches GitHub for this topic. It can take a few minutes until GitHub lists your mod. The name and description in the game come from your content pack.
