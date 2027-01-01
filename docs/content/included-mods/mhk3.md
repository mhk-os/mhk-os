# Moorhuhn Kart 3

This mod contains the tracks, drivers and items of Moorhuhn Kart 3. Its pack id is `mhk3`. [Included mods](index.md) describes what it shares with the others.

## Drivers

| Driver | Default kart | Special item |
| --- | --- | --- |
| Affe | Blue kart from Thunder, `mhkt.kart` | Banana Rain from Thunder |
| Alien | Orange kart, `mhk3.kart7` | Electroshocker from Thunder |
| Tod | Black kart from Thunder, `mhkt.kart4` | Ghost Ride |

Affe and Tod get the first kart of this mod if Thunder isn't installed.

Hand Reach and Seat Offset of the [driver](../reference/definitions.md#character-definition) make the hands meet the steering wheel in every kart. Affe also sits 12 cm higher than the others.

## Portraits

The picture of a driver is `Characters/<driver>/mhk3.<driver>_portrait.png`. The driver uses it for both Icon and Portrait.

!!! warning
    To change a portrait, overwrite the PNG and keep its `.meta` file. Unity finds the picture by the id in that file. Then copy the PNG to `Assets/MHK/UI/Samples` in the [game's repository](https://github.com/moorhuhn-os/mh-os) too, because the menu previews in the editor use the copy there.

## Shrinker

The ray goes through karts, so it can hit several of them. A hit kart has the effect `mhk3.hit.shrunk` for 5 seconds:

| What | Value |
| --- | --- |
| Size of the kart | 27% |
| Top speed | 27% |
| Acceleration | 50% |
| Speed at the moment of the hit | 27%, only the horizontal part |

The kart loses its speed at once and doesn't have to brake down to the new top speed. A kart in the air falls as before. The driver can't use items while small, and other karts flatten the small kart when they run into it.

## Speed pads

The effect `mhk3.buff.speed_pad` raises the top speed and the acceleration by 25%. It also multiplies the gravity by 1.5625, which is 1.25 × 1.25. Without that, a faster kart would fly much further over jumps and crests than the track was made for. If you change Max Speed Multiplier, set Gravity Multiplier to its square.

## Track variants

An asterisk marks the default.

| Track | Direction | Time of day | Weather |
| --- | --- | --- | --- |
| Egypt | Forward | Day*, Night | Clear*, Sandstorm |
| Pirate Isle | Forward*, Reverse | Day, Night* | Clear*, Rain |
| Robin Hood | Forward*, Reverse | Day*, Night | Clear*, Rain |
| Rome | Forward | Day*, Night | Clear*, Rain |
| Shlimalaya | Forward | Day*, Night | Clear*, Snow |
| Stone Age | Forward | Day*, Night | Clear*, Rain |
| UFO | Forward*, Reverse | Night* | None |
| Wild West | Forward | Day*, Night | Clear*, Rain |

The files of Pirate Isle and Shlimalaya are called `mhk3_pirate_island` and `mhk3_shimalaya`.

UFO only has Night, so players get no choice there. The definition exists because it turns the headlights on. Pirate Isle is lit well enough at night, so No Headlights is on in its night definition.
