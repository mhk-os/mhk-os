# Moorhuhn Kart Thunder

This mod contains the tracks, arenas and items of Moorhuhn Kart Thunder. Its pack id is `mhkt`. [Included mods](index.md) describes what it shares with the others. It has no drivers, but the drivers of Moorhuhn Kart 2 and 3 use its karts and some of its items.

## Tank

The Tank is Kröt's shell. Its files are called `panzer`. It lasts 10 seconds.

- Other karts that come within 1.75 m are pushed to the side and spin for 1 second. Everyone can drive through a kart while it spins, so it doesn't block the road.
- The Tank drives through stompers and other moving hazards. An explosion shows the hit. On the screen of the driver, the machine speeds up for a moment. For all others it keeps its normal timing.
- Normal walls still stop it.

The effects are `mhkt.buff.panzer` for the user and `mhkt.hit.panzer` for the other karts.

## Oil

The oil patch is a flat square with a picture of a puddle. You see the road around the puddle because the picture is transparent there. The material `oelspur_object` blends it with the road and doesn't write depth.

!!! warning
    If you replace `Powerups/Textures/oelspur_0001.png`, save the new picture with an alpha channel and leave Alpha Source in its import settings at `Input Texture Alpha`. Otherwise the whole square shows up on the road.

## Racing paths

The main path stays on the paved road, also on the island part of Macao. The alternative routes are shortcuts that leave the road on purpose. Don't move them onto it.

## Track variants

Barcelona, London and Paris are battle arenas that also have a race circuit. The game picks the arena for battles and the circuit for races. The parts of the circuit are in `<track>.circuit.unity`.

An asterisk marks the default.

| Track | Direction | Time of day | Weather | Course |
| --- | --- | --- | --- | --- |
| Barcelona | Forward*, Reverse | Day*, Night | Clear*, Rain | Arena*, Circuit |
| Beijing | Forward | Day*, Night | Clear*, Rain | Circuit |
| Berlin | Forward*, Reverse | Day*, Night | Clear*, Rain | Circuit |
| Dubai | Forward*, Reverse | Day*, Night | Clear*, Sandstorm | Circuit |
| Las Vegas | Forward*, Reverse | Day*, Night | Clear*, Rain | Circuit |
| London | Forward*, Reverse | Day*, Night | Clear*, Rain | Arena*, Circuit |
| Macao | Forward*, Reverse | Day*, Night | Clear*, Rain | Circuit |
| Mexico City | Forward*, Reverse | Day*, Night | Clear*, Rain | Circuit |
| Miami | Forward*, Reverse | Day*, Night | Clear*, Rain | Circuit |
| Paris | Forward*, Reverse | Day*, Night | Clear*, Rain | Arena*, Circuit |
| St. Petersburg | Forward*, Reverse | Day*, Night | Clear*, Snow | Circuit |
| Sydney | Forward*, Reverse | Day*, Night | Clear*, Rain | Circuit |
