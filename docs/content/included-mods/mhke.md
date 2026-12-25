# Moorhuhn Kart Extra

The mod has the pack id `mhke` and contains tracks and items from Moorhuhn Kart and Moorhuhn Kart Extra. [Included mods](index.md) describes what it shares with the others. It has no drivers, but some drivers of Moorhuhn Kart 2 use its karts.

The steering wheels of the 5 karts are up to 20 cm apart from front to back. Drivers slide along the seat to reach them, which works through Hand Reach in the [driver](../reference/definitions.md#character-definition).

## Scale of the tracks

The original games stored their tracks in 2 different scales. To get the original road widths and lap lengths in relation to the karts, the `Track` and `Lighting` objects in the scenes are scaled:

| Tracks | Scale |
| --- | --- |
| Outdoor, Scribble Blocks, Kart Track, Luna, Dockland | 1.495 |
| Desert, Canyon, Ice, Volcano, Booo! | 0.748 |

Children of these objects are scaled too. The item boxes have the opposite scale (0.6689 or 1.3369), so that they are as large as on other tracks. Do the same when you add an object that should keep its size.

The files of 3 tracks have other names than the game shows. Luna is `mhke_moon`, Dockland is `mhke_docklands` and Booo! is `mhke_graveyard`.

## Start sound

The original sound `G_START2` beeps at 3, 2 and 1 and ends with a long tone. The game has its own countdown, so the sound is cut into 2 files:

| File | Part of the original | Field in the [content pack](../reference/definitions.md#content-pack) |
| --- | --- | --- |
| `Audio/g_start2_count.ogg` | The first second, with 1 beep | Countdown Sound, played at every count |
| `Audio/g_start2_go.ogg` | The tone from second 3 on | Go Sound |

## Water Bomb

The bomb leaves a puddle for 30 seconds. A kart that drives through it can't be controlled for 2 seconds and spins at 6 turns per second. After that it faces forward at once. The values are in `Powerups/Effects/hit_waterbomb.asset`.

## Fireball

The fireball follows the road and hunts the race leader. It flies through all other karts, and other fireballs don't stop it. The prefab is `Powerups/Prefabs/Fireball.prefab`, which uses the [Track Fireball](../reference/powerups.md#track-fireball) component.

### Movement

| Field | Value |
| --- | --- |
| Speed | 54.1875 m/s |
| Lifetime | 60 s |
| Hover Height | 1.2 m |
| Look Ahead | 3 m |
| Turn Rate Degrees | 900 per second |
| Launch Steering Time | 0.3 s |
| Launch Turn Rate Degrees | 180 per second |

The fireball always starts forwards, even if the driver looks back. It leaves in the direction the kart points. If the kart stands across the road or faces the wrong way, the ball starts along the road.

If the kart points more than 5 degrees away from the road, the ball turns slowly during the Launch Steering Time. The shot then looks aimed and doesn't snap to the road. After that it steers with the normal turn rate.

The ball aims for a point on the racing line that is 3 m ahead. It takes an alternative route in 2 cases:

- The leader is on that route.
- The route is shorter and joins the main path before the leader's position.

The ball spins around its upright axis like a kart. The `Visual` child is turned by 90 degrees for this, and the mesh below it is turned back.

!!! warning
    The scale of the `Visual` child (0.5377778) and the Collision Radius (0.26666668 m) belong together. If you change one, change the other by the same factor, or the ball sinks into walls or stops in front of them. The Hit Radius of 1 m is separate.

The sound of the flight is at full volume within 2 m and ends at 60 m.

### Targeting

The target is always the race leader. During the first second (Self Target Delay), the ball ignores the kart that fired it. If that kart leads, the ball flies ahead without a target, so the driver can get away from it. After that it can hit its own driver too, as soon as it has left the kart.

The speed depends on where the ball is in relation to the leader:

| Position | Behaviour | Fields |
| --- | --- | --- |
| More than 4 m behind the leader's rear | Full speed | Speed |
| Closer than 4 m | Slows down to 95% of the leader's normal top speed | Leader Slow Distance, Leader Speed Share |
| Up to 12.75 m ahead of the leader | 85% of the leader's normal top speed | Waiting Press Distance, Waiting Near Speed Share |
| Further ahead | Creeps at 3 m/s for 0.2 seconds of every 0.5 seconds | Waiting Creep Speed, Waiting Pulse Duration, Waiting Pulse Period |

The normal top speed is the one without boosts. A leader who drives well can therefore stay ahead for a while, and a short mistake is enough to be hit. The distances count laps, so a leader who has crossed the finish line isn't mistaken for one who is far behind.

Close behind the leader, the ball sways up to 0.65 m to each side, once every 2.4 seconds (Pursuit Drift Width and Pursuit Drift Period). It really moves, so it stays on the road and can hit a wall. The sway ends shortly before the hit.

The ball stops following the road and steers straight at the leader when all of this is true:

- The leader is on the same path and at most 10.625 m away, both in a straight line and along the path (Leader Intercept Distance).
- The leader is at most 135 degrees away from the flight direction, so not right behind the ball.
- No wall is in between.

It then turns at up to 2700 degrees per second (Leader Intercept Turn Rate). This makes the ball turn sooner but doesn't make its hit radius larger.

A hit counts as soon as the ball is within 1 m of the kart's collision box, also while it waits at a wall. A wall between them blocks the hit. While the leader respawns or is protected after a respawn, the ball flies on and can't hit.

### Walls and roofs

Walls don't end the flight. The ball stops for 0.14 seconds (Wall Pause Time), then flies along the wall and away from it at half speed for 0.35 seconds (Wall Recovery Time). If it meets another wall in that time, it changes direction without a new stop.

If something on the racing line is in the way, such as the pillar in the arcade of Rome, the ball aims up to 2.4 m to the side.

The height follows the ground:

| Place | Behaviour |
| --- | --- |
| Low roof | The ball looks for the ground from below the roof and flies as high as there is room. |
| Lintel | It goes down first, then forward. |
| Ground more than 1 m below | This counts as a gap. The ball flies on level for up to 12 m. |
| Longer drop | It follows the ground down, at most as steeply as it moves forward. |
| End of a ramp | It flies level first, then goes down. |
| Fall zone | It ignores the zone, because fall zones only catch karts. |

The numbers for gaps and for the way around obstacles are constants in `TrackFireball.cs`.

### The hit

The effect `mhke.hit.fireball` boils the kart for 2.5 seconds. The driver can't do anything in that time and loses the held item and all boosts. At the end the kart respawns at its last safe point, because Respawn Back Distance is 0.

The look comes from the [Kart Melt](../reference/effects.md#kart-melt) component on `Powerups/Prefabs/KartBoilMelt.prefab`:

| Field | Value | Result |
| --- | --- | --- |
| Melt Completion | 0.28333333 | The kart is fully melted after 0.708 seconds. |
| Flattened Scale | 0.6666667 | The model shrinks to 2/3 of its size. |
| Pooling | 0.9 | The base spreads to almost twice its size. |
| Wobble Height | 0.025 | The surface ripples. |
| Ground Clearance | 0.02 | The pool stays 2 cm above the road, also on slopes. |
| Water Overlay | Light blue, alpha 0.55 | The kart gets a wet sheen. |

The shader `MHK/Lit` lowers the melted model by another quarter (`MHK_MELT_SAG`). Together with the scale, the kart ends at half its height. Only the model changes, the collision box stays the same.

The shader also draws the bubbles. There are 2 layers of them. The cells of the first are a third of the kart's height and those of the second a fifth. A cell has at most 1 bubble, and a fifth of the cells stay empty. A bubble's radius is 22 to 42% of its cell, and it swells and pops within 0.55 to 1.3 seconds. The second layer runs 1.3 times as fast.

A built mod contains its own copy of `MHK/Lit`. If the karts of a mod melt without bubbles, build that mod again with the current SDK.

A [Kart Animation Pause](../reference/effects.md#kart-animation-pause) on the same prefab stops the animations of kart and driver.

### Steam and water

3 prefabs in `Powerups/Prefabs` make the steam and water:

| Prefab | When it plays |
| --- | --- |
| `VFX_FireballSteam` | Wherever the ball ends, by a hit or because its lifetime is over |
| `VFX_BoilSteam` | On the kart until it is fully melted, with steam and droplets |
| `VFX_FireballWaterPop` | At the hit, as a bubble that bursts, with sparks and a flash |

| | Steam at the end | Steam on the kart | Droplets on the kart |
| --- | --- | --- | --- |
| Particles | 18 at once, then 16 per second | 14 per second | 18 per second |
| Most at a time | 31 | 24 | 12 |
| Lifetime | 1.7 to 2.5 s | 1 to 1.6 s | 0.3 to 0.55 s |
| Size at the start | 1.4 to 2.1 m | 0.4 to 0.7 of the kart | 0.03 to 0.06 of the kart |
| Size at the end | 135% | 160% | 40% |
| Speed upwards | 0.6 to 1.1 m/s | 0.55 to 0.85 | 0.65 to 1 |
| Drag | 1.5 | 0.8 | None |
| Fades out closer to the camera than | 2.5 m | 2.5 m | 0.5 m |
| Largest size on the screen | 25% | 20% | 5% |

The last 2 rows keep a camera right behind the kart from looking into a white wall. They also save time on slow graphics cards.

!!! warning
    `VFX_FireballSteam` makes new steam for 0.7083333 seconds, exactly until the kart is melted. If you change Duration in `hit_fireball.asset` or Melt Completion, set the Duration of the particle system to the first value times the second.

The steam uses `BoilSteamDense.png`. Its transparent pixels are white, because black ones would give the puffs a dark edge. The shader `MHK/Particle` lights the steam like the weather. It takes the ambient light, half of the sun and 0.6 of the lamps nearby, so steam is white by day and dim at night.

`FireballWaterPop.png` has 4 × 4 frames that play in 0.36 seconds. The last 2 frames are empty. The material has render queue 3010, which draws it on top of the steam.

### What comes from the original game

The behaviour was checked in the code of the original `MHKE-XXL.exe`:

| Address | What the code does |
| --- | --- |
| `0x41dba0` | Chooses the speed near the leader |
| `0x41de5c` | Steers at the leader instead of along the road |
| `0x41efc0` | Compares the squared distance on the ground plane and the direction to the leader |
| `0x436270` | Creates the fireball with the position and direction of the kart that fires it |
| `0x41f1a0` | Notes a collision |
| `0x41db55` | Reads that note while driving and starts the recovery |
| `0x41da6c` | Frees a stuck ball for a limited time |

The code was only read. Nobody measured the speeds, times or directions in the running game.

| Value | Origin |
| --- | --- |
| Distance bands for the speed | 300 units in the original, 12.75 m here |
| Distance for steering straight at the leader | 250 units in the original, 10.625 m here |
| 0.0425 m per unit | Chosen for this mod |
| Speed, lifetime and the shares of the leader's top speed | Chosen |
| Creeping in short moves | Chosen to feel like the original, which presses and releases the throttle |
| Steering after the launch and the turn rate near the leader | Chosen |
| Times at a wall | Chosen, only the stop and the recovery come from the original |
| Everything about the boil effect | Chosen |

The original compares the direction to the leader, but no record says if its limit was 135 degrees.

## Track variants

An asterisk marks the default. Every track can be driven in reverse.

| Track | Time of day | Weather |
| --- | --- | --- |
| Booo! | Day, Night* | Clear*, Rain |
| Canyon | Day*, Night | Clear*, Sandstorm |
| Desert | Day*, Night | Clear*, Sandstorm |
| Dockland | Day*, Night | Clear*, Rain |
| Ice | Day*, Night | Clear*, Snow |
| Kart Track | Day*, Night | Clear*, Rain |
| Luna | None | None |
| Outdoor | Day*, Night | Clear*, Rain |
| Scribble Blocks | Day*, Night | Clear*, Rain |
| Volcano | Day*, Night | Clear*, Rain |
