# Publish an asset pack

You publish asset packs on GitHub, like mods. You need a [GitHub account](https://github.com/signup) and [GitHub Desktop](https://desktop.github.com).

1. Open the [asset pack template](https://github.com/mhk-os/asset-pack-template) and choose `Use this template > Create a new repository`. Make it public.
2. In GitHub Desktop, choose `File > Clone repository` and select your new repository.
3. Copy your `pack.json`, `icon.png` and `Assets` into it.
4. In GitHub Desktop, enter a short summary such as `First version`. Choose `Commit to main`, then `Push origin`.

GitHub packs the files and makes a release. You can watch it in the Actions tab. Each later push to `main` makes a new release, and the game tells players about the update.

Players install the pack with the link of your repository. In the game they open `Mods > Asset Packs`, paste the link and choose Add, then Download and Apply.

!!! warning
    Only publish files that you made or are allowed to share.

## Share it without GitHub

Zip the pack folder and send it to someone. They put the zip into their asset pack folder and choose Reload.
