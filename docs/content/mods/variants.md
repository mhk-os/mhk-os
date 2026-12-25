# Track variants

A track can offer options such as night, rain or driving in reverse. Players choose them before the race. You can add options to your own tracks and to tracks from other mods.

## How it works

The game has these options:

| Group | Options |
| --- | --- |
| Direction | Forward, Reverse |
| Time of day | Day, Night |
| Weather | Clear, Rain, Snow, Sandstorm |
| Course | Arena, Circuit |

The game picks the course itself, an arena for battles and a circuit for races. Every track also has a mirror mode without an overlay.

A track offers an option when a Track Overlay definition says so. An overlay can bring its own scene. The game loads it on top of the track scene while the option is selected.

Players only get a choice when a track offers at least 2 options of a group. To offer night, add Day as well.

## Add a night option

1. Open the scene of your track.
2. Select the track definition and choose `MHK > Tracks > Track Variants`.
3. Under `Offer another option`, set Option to `Time of day/Night` and turn `Overlay scene` on.
4. Choose `Create overlay definition`.

![The Track Variants window](../img/mod/variant-window.webp){ width="380" }

The overlay scene is now open together with the track. You can't change the track while you edit the overlay.

Choose `Select overlay` in the window and set these fields of the [Track Overlay](../reference/track.md#track-overlay) component. Set the mode of each to Multiply.

| Field | Value |
| --- | --- |
| Sun Color | Light blue |
| Sun Intensity | 0.3 |
| Ambient | Grey blue |
| Background | Dark blue |

Turn on `Preview environment` in the Track Variants window to see the result.

![The night overlay with its preview](../img/mod/variant-night.webp)

Choose `Save overlay scene`, then Close. Create a second overlay for `Time of day/Day`, turn Default on and `Overlay scene` off.

The karts turn their headlights on at night. If the track is bright enough, turn on No Headlights in the overlay definition.

## Add rain, snow or a sandstorm

Create an overlay for the weather and drag one of the prefabs from `Packages > Moorhuhn Kart Open Source SDK > Prefabs > Weather` into its scene. The prefab brings the sound with it. Rain also makes the road wet and slippery.

Create an overlay for `Weather/Clear` too, without a scene.

## Add reverse

Create an overlay for `Direction/Forward` with Default turned on, and one for `Direction/Reverse` with `Overlay scene` turned on. The game turns the racing line and the start grid around by itself.

Drive the track in reverse and look for places that only work in one direction, such as a ramp or a jump. Add the missing parts to the overlay scene. To turn the arrows of speed pads, add their materials to Flip Textures.

## When 2 mods change the same track

If 2 mods have an overlay for the same track and option, the one higher in the player's mod list wins.
