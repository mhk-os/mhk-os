# More Tracks

The mod has the pack id `moretracks` and contains 16 tracks in 4 cups. [Included mods](index.md) describes what it shares with the others.

Scripts make the tracks. Read [Track generator](../internals/track-generator.md) before you change one, because the next run of the scripts replaces a scene you edited by hand.

## Cups

| Cup | Tracks | File in `Cups` | Id |
| --- | --- | --- | --- |
| Four Seasons | Tulip Valley, Coconut Cove, Firefly Fen, Alpine Pass | `moretracks_cup.asset` | `moretracks.cup_grand_tour` |
| Festive Cup | Stadium, Pinball Palace, Cakelandia, North Pole | `moretracks_cup_festive.asset` | `moretracks.cup_festive` |
| Timeless Cup | Ancient Greece, Scorpion Dungeon, Dusty Gulch, To Moon and Back | `moretracks_cup_timeless.asset` | `moretracks.cup_timeless` |
| Special Cup | Forest, Sketchbook Sprint, Thunderhead, The Junction | `moretracks_cup_special.asset` | `moretracks.cup_special` |

!!! warning
    Don't change the id of Four Seasons, even though it doesn't fit the name. Save files store the ids of the cups a player has won.

The cups leave Laps Override at 0, so each track has its own number of laps.

## Tracks

The lap length follows the main road. An asterisk marks the tracks with 2 laps, all others have 3.

| Track | Lap | Reverse | Bad weather | Music |
| --- | --- | --- | --- | --- |
| Alpine Pass | 2.11 km | No | Snow | Alpine polka |
| Ancient Greece | 2.18 km | Yes | Rain | Greek folk |
| Cakelandia | 1.93 km | No | Rain | Electro swing |
| Coconut Cove | 2.33 km | Yes | Rain | Soca |
| Dusty Gulch | 1.82 km | Yes | Sandstorm | Bluegrass |
| Firefly Fen | 2.02 km | No | Rain | Drum and bass |
| Forest | 2.06 km | No | Rain | Celtic folk |
| North Pole | 1.94 km | No | Snow | Christmas orchestra |
| Pinball Palace | 2.03 km | No | Rain | 1970s funk |
| Scorpion Dungeon | 2.12 km | No | Rain | Dark surf rock |
| Sketchbook Sprint | 1.97 km | No | Rain | Pop punk |
| Stadium | 1.94 km | Yes | Rain | Samba |
| The Junction* | 11.53 km | No | Rain | Dark drone without a beat |
| Thunderhead | 2.35 km | No | Rain | Power metal |
| To Moon and Back* | 5.72 km | Yes | Rain | Synthwave |
| Tulip Valley | 2.31 km | Yes | Rain | Jazz fusion |

Every track also has Day, Night and Clear. The defaults are Forward, Day and Clear.

## Side routes

The routes are Track Path objects with the names in the table. The last column is the length of the main road that the route replaces. Some routes are longer than the road but have another advantage, such as wind from behind or no obstacles.

| Track | Route | Length | Main road |
| --- | --- | --- | --- |
| Alpine Pass | `Route 1 (frozen lake)` | 172 m | 186 m |
| Ancient Greece | `Route 1 (olive grove)` | 153 m | 293 m |
| Cakelandia | `Route 1 (gingerbread house)` | 143 m | 179 m |
| Coconut Cove | `Route 1 (lagoon ford)` | 145 m | 230 m |
| | `Route 2 (treetops)` | 383 m | 467 m |
| Dusty Gulch | `Route 1 (hoodoo trail)` | 186 m | 200 m |
| | `Route 2 (dune trail)` | 305 m | 286 m |
| | `Route 3 (west railroad)` | 619 m | 510 m |
| | `Route 4 (railroad tunnel)` | 479 m | 561 m |
| Firefly Fen | `Route 1 (plank run)` | 153 m | 231 m |
| Forest | `Route 1 (stream bed)` | 174 m | 212 m |
| North Pole | `Route 1 (conveyor belt)` | 321 m | 335 m |
| | `Route 2 (lantern channel)` | 261 m | 254 m |
| Pinball Palace | `Route 1 (rollover alley)` | 163 m | 225 m |
| Scorpion Dungeon | `Route 1 (dry sluice)` | 173 m | 211 m |
| Sketchbook Sprint | `Route 1 (bookmark)` | 156 m | 202 m |
| Stadium | `Route 1 (pitch)` | 100 m | 115 m |
| The Junction | `Route 1 (sky serpent)` | 175 m | 229 m |
| | `Route 2 (high gear)` | 212 m | 185 m |
| | `Route 3 (clinker chute)` | 270 m | 384 m |
| | `Route 4 (eclipse)` | 188 m | 363 m |
| | `Route 5 (salt mirror)` | 204 m | 343 m |
| Thunderhead | `Route 1 (air mail)` | 251 m | 222 m |
| To Moon and Back | `Route 1 (crater floor)` | 179 m | 225 m |
| | `Route 2 (terminal cut)` | 161 m | 239 m |
| | `Route 3 (canal express)` | 198 m | 193 m |
| Tulip Valley | `Route 1 (barn)` | 88 m | 98 m |
| | `Route 2 (dairy lane)` | 222 m | 216 m |

The minimap shows only the main road, so players have to find the routes.

## What all tracks share

Rows of 4 item boxes are about 450 m apart. Each side route has a special box in its middle, and the main road has one between 2 rows near the middle of the lap.

The places where a kart is reset depend on the surroundings:

| Place | Where the reset is |
| --- | --- |
| Road with a barrier | An invisible curtain above the barrier, up to 11 m high. It catches karts that fly over. |
| Open country | On the ground beyond the area that karts may use |
| Water | Where it is deeper than 0.8 m. At North Pole the limit is 0.3 m. |
| Jump | On a floor below the gap |

Most moving obstacles flatten a kart that touches them. They leave a free lane, and Ai Avoids is on, so that computer drivers steer around them.

Speed pads use `moretracks.buff.speed_pad`. It raises the top speed and the acceleration by 25% for 3 seconds.

5 tracks have a render distance of their own to save time on the graphics card. Fog starts at 70% of it and hides everything at 100%. The Render distance setting of the player scales it, to 75% in the Low preset and to 150% in the High preset.

| Track | Render distance |
| --- | --- |
| Firefly Fen | 260 m |
| Pinball Palace | 320 m |
| Thunderhead | 380 m |
| Tulip Valley | 450 m |
| To Moon and Back | 600 m |

## Track by track

### Alpine Pass

- The last 203 m go straight down a ski slope that is up to 60 m wide. 48 pines stand on it, so the racing line is narrower there than the road.
- At the bottom, the road to the right is a dead end behind barricades. The lap goes left.
- At the sawmill, only the crane in the middle can hit karts. It lowers its logs into the right lane every 12.6 seconds. The other 2 cranes and the 6 gondolas are decoration.
- The ice of the frozen lake has 3 holes.

### Ancient Greece

- 3 carts cross the whole width of the street in the potters' yard. Each needs between 6.3 and 7.6 seconds for both ways.
- The paved squares and the ground next to the road have the same grip as the road.
- The 4 speed pads in the stadium are on alternating sides.

### Cakelandia

- A rolling pin crosses the road every 2.8 seconds.
- 3 star cutters come down in the oven, on alternating sides, every 3.6 seconds.

### Coconut Cove

- Karts can drive through the shallow water of the lagoon, but it slows them down.

### Dusty Gulch

- About 40% of the lap is on a railway. 2 trains drive on it at 14 m/s against the direction of the race, half a railway apart. One comes every 66 seconds and flattens karts.
- Next to the rails are wide strips of loose sand. They slow karts down but are the way to dodge a train. For computer drivers they count as road, so that they use them.
- A mine cart crosses the road every 6 seconds and waits 3.5 seconds on each side.
- The signals and the whistles follow the trains.

### Firefly Fen

- The current in the shallow water pushes karts along at 8 m/s.
- 4 bullfrogs flatten every kart that touches them, also from the side.
- 3 fishing lamps come down every 4.6 seconds.
- 258 m of the lap are under a roof and stay dry in rain.

### Forest

- The log flume has 4 currents on alternating sides. Each pushes karts at 4.5 m/s. The other half of the flume is dry.
- Because of the currents, the track has no reverse.
- 2 logs cross the road at the sawmill, 2 more roll in on the climb, and an acorn swings over the ridge.

### North Pole

- The conveyor belt pushes karts forward at 6 m/s. The texture of the belt moves at the same speed, so change both together. The belt only works in one direction, so the track has no reverse.
- 4 presses stand along the belt on alternating sides. Each comes down every 3.2 seconds, one after the other, and covers 40% of the belt.
- 2 sleighs come towards the karts, each every 16 seconds.
- The ice has 12 holes with red and white rims.

### Pinball Palace

- 12 bumpers throw karts back at 16 m/s but don't spin them.
- The 4 flippers throw karts back at 12 m/s. The effect `moretracks.hit.flipper` spins the kart and locks the controls for 0.2 seconds.
- 2 silver balls roll across the whole width of the table and flatten karts.

### Scorpion Dungeon

- The lap is under a roof from 330 to 1,920 m, so 1.59 km stay dry in rain.
- 107 baked lights light up the dungeon.
- 4 stone pincers come down, and 4 pendulums swing from wall to wall every 2 seconds. One of the pendulums hangs over the dry sluice.

### Sketchbook Sprint

- Wet paint (`moretracks.wet_paint`) leaves 48% of the grip and chalk dust (`moretracks.chalk_dust`) 61%.
- 3 erasers roll across the pencil case, at different times.

### Stadium

- Players, goalkeepers, balls and the tram flatten karts. The inflatable mascot is only an obstacle.
- The players are the model of Moorhuhn from Moorhuhn Kart 2. Its pose and mesh are saved in `Source/blender/stadium_player.npz`, so a normal build of the track doesn't need the other mod. To extract them again, clone both mods next to each other and run `python3 Source/blender/stadium_player.py ../mhk-os-mhk2-mod` with the folder of the Moorhuhn Kart 2 mod. The script needs NumPy, SciPy and Pillow.

### The Junction

The start is on a station in the void. 4 worlds follow, and a causeway in the void connects each with the next:

| World | Length | Route |
| --- | --- | --- |
| Sun Court, ruins | 1.89 km | `Route 4 (eclipse)` |
| Vitriol, a refinery | 1.65 km | `Route 1 (sky serpent)` |
| Tide Reef, under water | 2.02 km | `Route 5 (salt mirror)` |
| The clockworks | 2.36 km | `Route 2 (high gear)` |

- Tide Reef counts as sheltered, so no rain falls there.
- When half of the field starts lap 2, the void breaks apart. 40 pieces of the road fall, one after the other. The 4 worlds stay whole.
- From then on, meteors land in the void at a new random place every 6.4 seconds. The fire of a large one reaches 6.4 m and that of a small one 4.8 m. A kart in it blows up and respawns. Online, all players see them at the same places. In a time trial they are the same in every run, so that ghosts fit.
- The track has no fixed render distance. The islands fade into the sky between 85 and 150 m, and the camera draws nothing beyond that.

### Thunderhead

- Wind pushes karts at 2.5 to 8 m/s. The windsocks show its direction. The air mail route is longer than the road but has the strongest wind from behind.
- In the hangar, 2 loads come down every 6 seconds, each in another lane.
- 2 biplanes land on the road every 10 seconds, the red one on the right and the blue one on the left. Their wings flatten karts too.

### To Moon and Back

- 3.99 km of the lap are in the city and 1.73 km on the Moon.
- On the Moon, `moretracks.moon_gravity` sets gravity to 45% and grip to 150%. The jump over the pit is 12 m long, which only works because of this. All other jumps in the mod are 5.4 to 7.5 m long.
- It doesn't rain on the Moon.
- In 6 places, flying cars come down into the racing line.

### Tulip Valley

- 2 tractors drive in circles at the cheese market, 7 seconds for each round. Each uses one side of the road, and there is room between them.

## Gates between worlds

To Moon and Back and The Junction have gates that move karts to another part of the scene. They are pairs of [Track Zone](../reference/track.md#track-zone) components of the kind Portal. The racing line continues through the empty space between the 2 ends, so it is longer than the lap a kart drives:

| Track | Racing line | Crossings | Skipped at each | Lap |
| --- | --- | --- | --- | --- |
| To Moon and Back | 5,893 m | 2 | 88 m | 5,717 m |
| The Junction | 12,812 m | 8 | 160 m | 11,532 m |

- The minimap shows only the part of the track that the player is in.
- A second camera draws the view through a gate. With the Low graphics preset, only the largest gate on the screen has a live view. The others show a picture that the `preview` snippet makes.
- The `Transfer bridge` objects are for old versions of the game that don't know gates. The current game turns them off.

## Water

The game recognises water by the name of its material. If it finds one of these words, it shows the HD water shader with waves, depth and foam:

`Water`, `Sea`, `Ocean`, `Pond`, `Lake`, `Wasser`, `Meer`, `Teich`

The word must stand alone, with no other letter next to it. `TV_Water` and `CC_Sea` work. `CC_Waterfall` doesn't, so a waterfall keeps its own texture. The material must use the shader `MHK/Lit`, have fog turned on and not glow.

Players turn this on and off with the HD water setting. It is off in the Low preset, so check how your water looks without it.

Foam appears where the ground is just below the surface. On water narrower than about 70 m, the game limits the foam to about a tenth of the width. Let the water surface reach a little into the banks, or a gap shows at the shore.

## Lighting

The settings are in `Tracks/Shared/moretracks_lighting.asset`. Barriers, plants, mountains and the sea aren't part of the bake.

The bake separates parts with cut-out textures from their models. It stores these meshes in `<track>/<track>_CutoutSplits.asset` next to the lightmaps. The scene needs the file, so commit it.

## Layout keys for special parts

These keys of `ctx.layout` in a track module make the parts that only some tracks have. The [Track generator](../internals/track-generator.md) page explains the rest of the module. Positions are in the units of the layout, which are twice as large as metres in the game.

| Key | What it does | Example |
| --- | --- | --- |
| `laps` | Number of laps if it isn't 3 | The Junction |
| `itemRows` | Positions of the item box rows along the racing line, including the space inside gates | The Junction |
| `bakedLights` | Point lights for the bake with `pos`, `color`, `intensity` and `range`. The range is in metres in the game. | Scorpion Dungeon |
| `skyRegion`, `skyRegions` | Boxes with their own sky. `sheltered` keeps the weather out. | To Moon and Back |
| `events` | Something that starts once for all drivers, with a `lap` and the `fraction` of the field that must have reached it | The Junction |
| `impacts` | Falling objects that start with an event, with the stretches where they land | The Junction |

A moving part in `movers` can have these keys too:

| Key | What it does |
| --- | --- |
| `event` | Starts the animation with an event and not at the start of the race |
| `once` | Plays it once and keeps the last pose |
| `platformUntil` | Makes the part solid ground until this time in seconds |
| `soundAt` | Plays the sound at this time of each round. Without it, the sound loops. |
