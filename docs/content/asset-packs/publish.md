# Publish an asset pack

You publish asset packs on GitHub, like mods. You need a [GitHub account](https://github.com/signup) and [GitHub Desktop](https://desktop.github.com).

Your pack folder already has the files GitHub needs, because they are part of the [asset pack template](https://github.com/moorhuhn-os/asset-pack-template). If you made the pack without the template, copy `.github`, `.gitattributes` and `.gitignore` from it first.

1. Open `README.md` in your pack folder and describe your pack. GitHub shows this text on the page of your repository.
2. In GitHub Desktop, choose `File > Add local repository` and select the `my-pack` folder.
3. GitHub Desktop says that the folder isn't a repository yet. Choose `create a repository`, then `Create repository`.
4. If it asks about Git LFS, choose `Initialize Git LFS`. It stores the pictures and sounds.
5. Choose `Publish repository` and turn off `Keep this code private`. The game can only download public packs.

GitHub packs the files and makes a release. You can watch it in the Actions tab of your repository.

## Publish an update

1. Change the files in your pack folder.
2. In GitHub Desktop, enter a short summary such as `Brighter sand` and choose `Commit to main`.
3. Choose `Push origin`.

GitHub makes a new release, and the game tells players about the update.

## Install it

Players install the pack with the link of your repository. In the game they open `Mods > Asset Packs`, paste the link and choose Add, then Download and Apply.

!!! warning
    Only publish files that you made or are allowed to share.

## Share it without GitHub

Zip the pack folder and send it to someone. They put the zip into their asset pack folder and choose Reload.
