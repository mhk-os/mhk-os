# Set up Unity

On this page you install the tools and create an empty mod.

## Install the tools

| Tool | Why you need it |
| --- | --- |
| [Unity Hub](https://unity.com/download) | Installs Unity. The free Personal license is enough. |
| Unity 6000.6.4f1 | The editor. Use this exact version, because the game runs on it. |
| [Git](https://git-scm.com/downloads) and [Git LFS](https://git-lfs.com) | Download the template and the SDK |
| [Python 3](https://www.python.org/downloads/) | Runs the script that names your mod |
| [The game](https://github.com/moorhuhn-os/mh-os/releases/latest) | To test your mod |

After you installed Unity Hub, open [this link](unityhub://6000.6.4f1/12bfff696524) to install the right Unity version. If the link doesn't work, find 6000.6.4f1 in the [download archive](https://unity.com/releases/editor/archive).

The Unity installer asks for modules. You don't need any for this tutorial, because GitHub builds the mod for the other systems when you publish it.

## Download the template

Create a folder for your mods and open a terminal in it. On Windows, right-click the folder and choose `Open in Terminal`. On macOS, open Terminal, type `cd `, drag the folder into the window and press Return.

Run these commands:

```sh
git lfs install
git clone --depth 1 --filter=blob:none --sparse https://github.com/moorhuhn-os/mh-os
git -C mh-os sparse-checkout set Packages/org.mhos.sdk
git clone https://github.com/moorhuhn-os/mod-template first-mod
```

The first command turns on Git LFS, which stores large files. The next 2 download the SDK, about 40 MB. The last one downloads the Unity project for your mod.

!!! warning
    Keep both folders next to each other and don't rename `mh-os`. The mod finds the SDK there.

## Name your mod

Run this in the `first-mod` folder:

=== "macOS and Linux"

    ```sh
    python3 Tools/new-mod.py firstmod "First Mod" --empty
    ```

=== "Windows"

    ```sh
    py Tools\new-mod.py firstmod "First Mod" --empty
    ```

`firstmod` is the pack id. It starts with a letter and can contain lowercase letters, digits and underscores. `First Mod` is the title that players see.

Without `--empty`, the project keeps a finished example with the same kind of driver, powerup and track that you build in this tutorial. To compare, clone the template again into another folder next to `mh-os`, for example `example-mod`, and run the script there without `--empty`.

## Open the project

1. In Unity Hub, choose `Add > Add project from disk` and select the `first-mod` folder.
2. Open the project. The first start takes a few minutes, because Unity imports all files.
3. If a window about MCP for Unity opens, close it. It connects [AI agents](../ai-agents.md) to Unity, and you don't need it for this tutorial.

## Find your way around

![The Unity editor with a track scene](../../img/mod/track-new.webp)

| Window | What it shows |
| --- | --- |
| Hierarchy (left) | The objects in the open scene |
| Scene (middle) | The scene in 3D |
| Inspector (right) | The settings of what you selected |
| Project (bottom) | The files of your project |
| Console (tab at the bottom) | Messages and errors |

To move in the Scene window, hold the right mouse button and use ++w++ ++a++ ++s++ ++d++. Press ++f++ to jump to the selected object.

## Describe your mod

In the Project window, open `Packages > First Mod` and select the `FirstMod` asset. This is your content pack. Enter your name under Author and a sentence under Description.

![The content pack in the Inspector](../../img/mod/pack.webp){ width="380" }

You can hover over a field to read what it does. The same texts are in the [reference](../../reference/definitions.md#content-pack).

Next, you [add a driver](driver.md).
