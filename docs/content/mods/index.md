# Mods

A mod adds content to the game. You make it in Unity, a free game editor, by filling in forms and placing objects in a scene.

## No programming

Mods contain no scripts, and the game wouldn't run them. The game's SDK comes with ready-made parts that you combine. A mine, for example, is a prefab with a Placement Powerup that drops it and a Hazard Trap that hits karts.

If your idea needs a part that doesn't exist, [ask for it](https://github.com/moorhuhn-os/mh-os/issues) or add it to the SDK. All mods can use it after that.

## What a mod consists of

| Part | What it is |
| --- | --- |
| Content pack | The asset that describes the mod and lists everything in it |
| Definition | An asset that describes one piece of content, such as a driver or a track |
| Prefab | A saved object with its model and components |
| Track scene | A Unity scene with the road, the scenery and the racing line |

Every piece of content has an id that starts with the id of its pack, such as `firstmod.cubebot`. The game uses the id in save files and online. Don't change it after you publish the mod.

## Where to start

The tutorial builds one small mod from start to finish:

1. [Set up Unity](first-mod/setup.md)
2. [Add a driver](first-mod/driver.md)
3. [Add a powerup](first-mod/powerup.md)
4. [Add a track](first-mod/track.md)
5. [Test the mod](first-mod/test.md)
6. [Publish it](first-mod/publish.md)

![The finished tutorial mod in a race](../img/game/race.webp)

To look something up, use the [reference](../reference/definitions.md). It lists every definition and component with its fields.
