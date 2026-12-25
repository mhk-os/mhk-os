# TINcan Race

This mod contains the tracks, drivers and items of TINcan Race. Its pack id is `tincan`. [Included mods](index.md) describes what it shares with the others.

## Drivers

The drivers are vehicles themselves, so they race without a kart. Players can still choose a kart for them, but computer drivers never do. These fields of the [driver](../reference/definitions.md#character-definition) set this up, with the same values for all 7:

| Field | Value | Why |
| --- | --- | --- |
| Races Without Kart | On | |
| Default Kart | Empty | A driver with a default kart would use it. |
| No Kart Offset | 0, -0.307, -0.04 | Puts the wheels or feet on the ground |
| No Kart Scale | 0.6 | Makes the robot about as high as a driver of Moorhuhn Kart on a kart |
| No Kart Mounts | A box around the body | Held items hang on it, so a hammer is in the robot's hands. |

The stars around a dazed driver come from the SDK. Don't add them to the models.

## Items

| Item | What to know |
| --- | --- |
| Self Guiding Missile | It always starts forwards, even if the driver looks back (Allow Backwards is off). |
| Fire Ring, `tincan.firering` | This is the flame thrower of the original game. It burns all karts within 11.14 m around the user. |
| Jamming Signal | Its wave reaches 17.14 m, the same as the Radius that decides who is hit. The `Wave` object in the prefab has a scale of 10 for this, so change both together. |
| Ram | It raises the top speed by 20% for 10 seconds, to 126 km/h at 150cc. |

A jammed kart flickers like a TV with a bad signal (Glitch Visual in `tincan.hit.jammed`). Its driver plays the Dizzy animation.

The Ram and the Star work the same way when they meet something:

- Other karts are pushed to the side and spin for 1 second. Everyone can drive through a kart while it spins.
- Loose props such as crates fly away.
- The user drives through stompers and other moving hazards. An explosion shows the hit, and the machine speeds up for a moment on the screen. For the other drivers it keeps its normal timing.
- Normal walls still stop the user.

The moving machines of the tracks use `tincan.hit.crushed`. It squashes kart and driver flat for 2 seconds, then the kart respawns.

## Special items

Each driver has a special item, which only comes from special boxes. The definitions are in `Powerups/Specials`.

| Driver | Item | What it does |
| --- | --- | --- |
| Ballboy | Beach Balls | Throws 30 balls around him within 1.5 s. They bounce for 5 to 7 s. A kart that touches one spins and is thrown up. The balls never hit Ballboy, and karts can't drive onto them. |
| Bob | Drill | The kart hops on a jackhammer for 3.5 s, with a small leap at the start. Karts it touches are flat for 1.5 s but don't respawn. |
| Jet | Jets | A boost of 4 s with the same strength as the Turbo Oil, which lasts 5 s. |
| Mario | Star | For 4 s nothing can hit him and his top speed is 35% higher, 142 km/h at 150cc. He rams other karts as described above. |
| Rudy | Flamethrower | Burns karts up to 9 m ahead for 4 s, in a cone of 40 degrees. |
| TINcan! | Mystery Can | Gives him the special item of another driver to use later. Only drivers from the mods of the race count. Online, the server chooses it. |
| Viper | Phase | Drives him along the road at 150 km/h for 2 s, through everything in the way. Karts he passes get an electric shock. |

Phase follows the racing path. It stays on an alternative route if Viper is already on one, but it never enters one.

The icons in `Powerups/Specials/Icons` are generated pictures in the style of the original icons.

## Special boxes

Each track has 2 special boxes. Battles have them too.

| Track | On an alternative route | On the main road |
| --- | --- | --- |
| Courtyard | `Route 1`, the wide loop late in the lap | At 35% of the lap |
| Entrance Hall | `Route 2`, the long route soon after the start | At 62% |
| Forecourt | `Route 3`, the shortcut across the open floor | At 23% |
| Laboratory | `Route 2`, the early shortcut | At 62%, after a sharp bend |
| Office Level | `Route 4`, the shortcut late in the lap | At 23%, at the foot of the ramp |
| Production | `Route 1`, at the start of the shortcut past the conveyor belts | At 61% |
| Ventilation | `Route 1`, the raised route | At 80%, after a sharp bend |
| Warehouse | `Route 2`, the long shortcut late in the lap | At 27% |

If you move one, keep to these rules:

- The box on the route is in the middle, so only drivers who take the route get it.
- The box on the main road is after a bend and to one side of the racing line, so drivers have to decide. It is far away from the other special box.
- A special box is at least 35 m away from the normal boxes and never blocks the whole road.

## Racing paths

The [rules for all mods](index.md#racing-paths) apply. What counts as the edge of the road depends on the track:

- In Warehouse and Production, the painted road and the conveyor belts limit the main path. In Production it follows the painted S-bend and doesn't cut across the floor.
- On the other tracks, the walls and the edges of the floor limit it.

## Lighting

`tincan_lighting.asset` contains the light settings of all tracks. To bake them, open a track scene and choose `MHK > Lighting > Bake Open Track Scenes`.

The shadows of the sun have a strength of 0.6 (Sun Shadow Strength), so that you can still see the road in the shade. Production and Ventilation have 1.

In Office Level, the storage room on `Route 4` is dark on purpose, as in the original game. 2 things keep it dark:

- Its ceiling, the object `decke:L15`, has the material `deckenlampen_hörsaal_leuchtmittel_aus`, which doesn't glow.
- The Object Pattern of the ceiling lamps in `tincan_lighting.asset` lists the ceilings `decke:L1` to `decke:L14` one by one and leaves out this one, so the bake puts no lights there.

!!! warning
    In Ventilation, the light `Props/traforaum_flash` was placed by hand. It flashes in time with the electric arcs in the transformer room and plays `traforaum_flash.anim`. If you import the track from the original files again, the light is gone and you have to add it again.

## Track variants

Every track can be driven in reverse. Courtyard and Forecourt are outdoors, so they also have Day, Night, Clear and Rain. Forward, Day and Clear are the defaults.
