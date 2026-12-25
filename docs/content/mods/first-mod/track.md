# Add a track

On this page you create an oval, bend it and add item boxes and scenery.

## Create the track

1. Choose `MHK > Tracks > New Track...`
2. Name it `checker_oval` and save it in the `Tracks` folder that opens.

You get a scene with a small oval that is ready to race. The track definition, the road and the materials are in the same folder.

![The new track](../../img/mod/track-new.webp)

Expand `Shared` in the Hierarchy to see these objects:

| Object | What it is for |
| --- | --- |
| `Track` | The root of the track with a [Track Runtime](../../reference/track.md#track-runtime) component |
| `RacingLine` | The line that computer drivers follow. It also measures the laps. |
| `Grid` | 8 start positions |
| `ItemBoxes` | An empty object for item boxes |
| `Ground` and `Road` | What the karts drive on |
| `Environment` | Lights and scenery |

## Bend the road

Select `RacingLine`. The Scene window now shows the line with its points, which Unity calls nodes.

| To do this | Do this |
| --- | --- |
| Move a point | Click it and drag the arrows |
| Add a point | Select a point, then click the green ball before or after it |
| Delete a point | Select it and press ++delete++ |
| Change the width | Drag the cube at the side of the selected point |

![The racing line with moved points](../../img/mod/track-line.webp)

The road doesn't follow by itself. When you like the line, choose `MHK > Tracks > Update Road From Racing Line`.

![The road follows the line again](../../img/mod/track-road.webp)

Keep the grid on the road. If you moved the start, move the slots in `Grid` as well.

In the Inspector of `RacingLine`, choose `Validate track`. The Inspector then lists problems, such as a start position off the road or a missing checkpoint.

!!! tip
    The flat road is only a start. For a real track, model the road in a 3D program, import it and delete the `Road` object. Put your road on the Track layer, give it a Mesh Collider, and keep the racing line in its middle.

## Add item boxes

1. In the Project window, open `Packages > Moorhuhn Kart Open Source SDK > Prefabs > ItemBox`.
2. Drag the `ItemBox` prefab onto the `ItemBoxes` object 4 times.
3. Place the boxes in a row across the road, about 2.5 m apart and 0.63 m above the ground.
4. Copy the row and place it on the other side of the track.

![A row of item boxes](../../img/mod/item-boxes.webp)

Save the scene. Then choose `MHK > Tracks > Bake Online IDs in Active Scene`. It numbers the boxes, so that all players see the same ones online.

Do this again when you add boxes later. Drag in the prefab for each new box, because a copy of a finished box has the same number as the original.

## Add scenery

Add everything else below `Environment`. For the checker look, place a few cubes along the inside of the track. Use materials with the `MHK > Lit` shader. Save the scene when you are done, because the build only includes saved scenes.

![The finished track](../../img/mod/track-done.webp)

You can also add moving parts:

- [Track Zone](../../reference/track.md#track-zone) makes speed pads and portals.
- [Track Surface](../../reference/track.md#track-surface) sets the grip and sound of ice or sand.
- [Track Hazard](../../reference/track.md#track-hazard) hits karts with a moving object.

## Take the preview picture

Move the view in the Scene window until the track looks good. Then choose `MHK > Tracks > Take Preview From Scene View`. The picture shows up in the track selection.

## Make a cup

A cup is a championship. Create the folder `Cups`, choose `Create > MHK > Content > Cup` and name it `goo_cup`. Add your track to Tracks.

Next, you [test the mod](test.md).
