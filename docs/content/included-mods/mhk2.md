# Moorhuhn Kart 2

This mod contains the tracks, drivers and items of Moorhuhn Kart 2. Its pack id is `mhk2`. [Included mods](index.md) describes what it shares with the others.

## Drivers

The default karts come from all 4 Moorhuhn Kart mods, and 3 of the special items come from Thunder. The default kart is only for players. Computer drivers take a random kart.

| Driver | Default kart | Special item |
| --- | --- | --- |
| Hank | Pink kart, `mhk2.kart3` | Molehill |
| Kröt | Green kart, `mhk2.kart5` | Tank from Thunder |
| Lesshuhn | Orange kart from Extra, `mhke.kart3` | Silver Feather |
| Moorfrosch | Green kart from Extra, `mhke.kart4` | Leapfrog |
| Moorhuhn | Red kart from Moorhuhn Kart 3, `mhk3.kart1` | Wings from Thunder |
| Pumpkin | Pink kart from Thunder, `mhkt.kart6` | Pumpkin Grenade |
| Schneemann | Blue kart from Extra, `mhke.kart2` | Snowball from Thunder |

If the mod with the default kart isn't installed, the driver gets the first kart of this mod.

Hand Reach and Seat Offset of the [driver](../reference/definitions.md#character-definition) make the hands meet the steering wheel in every kart. Check a few karts from different mods after you change them.

In the karts of this mod, the steering wheel is part of the body's mesh. An empty object called `SteeringWheel` marks its centre for the game. Move it along if you change the model.

## Pumpkin Grenade

The files are in `Powerups/PumpkinGrenade`. The grenade hits karts in 3 ways:

| Hit | Reach | Effect |
| --- | --- | --- |
| Direct hit | 3 m | `mhk2.hit.shotdown`, the same as a missile |
| Splash of the explosion | 6 m | `mhk2.hit.pumpkin_splash` |
| Ring of fire on the ground | 11 m | `mhk2.hit.pumpkin_fire` |

The ring spreads for 1 second, burns for 1.5 seconds and then fades.

The effects of the splash and the fire are based on the game's Blast reaction. The kart stops while the driver plays the Shot Down animation, then it comes back on the track. Unlike with Blast, the kart keeps its held item and its boosts. The fire leaves smoke and a burnt kart, and the splash leaves neither.

## Track variants

An asterisk marks the default.

| Track | Direction | Time of day | Weather |
| --- | --- | --- | --- |
| Castle | Forward | Day, Night* | Clear*, Rain |
| Egypt | Forward | Day*, Night | Clear*, Sandstorm |
| Factory | Forward | None | None |
| Island | Forward | Day*, Night | Clear, Rain* |
| Mine | Forward | Day*, Night | Clear*, Rain |
| Moorhuhn X | Forward*, Reverse | Day*, Night | Clear*, Rain |
| Swamp | Forward | Day*, Night | Clear*, Rain |
| Winter | Forward | Day, Night* | Clear, Snow* |

Castle is lit well enough at night, so No Headlights is on in its night definition.

A championship races each track with its defaults. Island in Championship 1 is the exception. It is dry there, as in the original game. The Variants field of `Cups/cup1.asset` sets this with `core.clear`.
