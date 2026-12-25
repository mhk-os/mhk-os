# Add a powerup

On this page you build the Goo Mine. The player drops it on the road, and the next kart that drives over it slides for 3 seconds.

A powerup needs 3 things:

- a status effect that says what happens to the kart
- a prefab that says how the item behaves in the world
- a definition that puts both into the item boxes

## Create the effect

1. Create the folder `Effects` in First Mod. In it, choose `Create > MHK > Content > Status Effect` and name the asset `goo`.
2. Under Reaction, click the circle and choose Slip. A reaction is a finished effect with animation and sound. Yours starts as a copy of it.
3. Change these fields:

    | Field | Value | Result |
    | --- | --- | --- |
    | Duration | 3 | The effect lasts 3 seconds |
    | Max Speed Multiplier | 0.5 | The kart reaches half its top speed |
    | Grip Multiplier | 0.3 | The kart slides |

![The goo effect](../../img/mod/goo-effect.webp){ width="380" }

A blue bar marks the fields you changed. All others still follow the reaction.

## Build the mine

1. Create the folder `Powerups/goo_mine` with a green material called `Goo` that uses the `MHK > Lit` shader.
2. In an empty scene, create an empty object called `GooMine` at 0, 0, 0.
3. Add a `3D Object > Sphere` below it and name it `Model`. Set its position to 0, 0.15, 0 and its scale to 1.8, 0.5, 1.8. Give it the `Goo` material and remove its Sphere Collider, or karts will crash into it.

![The mine in the Scene window](../../img/mod/goo-prefab.webp)

Now select `GooMine` and add 3 components with the Add Component button:

1. `MHK > Powerups > Placement Powerup` drops the item behind the kart. Turn Throw Forward off.
2. `MHK > Powerups > Hazard Trap` hits karts that touch the item. Set Effect to `goo`, Radius to 1.6 and Lifetime to 30.
3. `MHK > Track > Minimap Blip` shows the mine on the minimap. Set Color to green.

![The Hazard Trap and Minimap Blip components](../../img/mod/goo-hazard.webp){ width="380" }

Drag `GooMine` into the `goo_mine` folder to save it as a prefab.

## Build the held item

While a player holds the item, the kart shows a small model of it. Create another empty object called `GooMineHeld`, with a sphere at 0, 0, 0 and a scale of 0.8, 0.25, 0.8. Give the sphere the `Goo` material, remove its collider and save the object as a prefab too. It needs no components.

## Create the definition

1. In the `goo_mine` folder, choose `Create > MHK > Content > Powerup` and name the asset `goo_mine`.
2. Set these fields:

    | Field | Value |
    | --- | --- |
    | Use Prefab | `GooMine` |
    | Held Prefab | `GooMineHeld` |
    | Charges | 2, so the player can drop 2 mines |
    | Ai Usage | Defensive, so that computer drivers drop it when someone is behind them |

3. Choose `MHK > Content > Render Missing Previews, Portraits & Icons` to make the icon.

![The definition of the Goo Mine](../../img/mod/goo-definition.webp){ width="380" }

The powerup is now in the item boxes of every track.

## Ideas for other powerups

Each kind of item has its own component. Put one of them on the use prefab:

| Component | What it makes |
| --- | --- |
| [Self Effect Powerup](../../reference/powerups.md#self-effect-powerup) | A boost or shield for the player |
| [Projectile Powerup](../../reference/powerups.md#projectile-powerup) | Something that flies ahead or follows a kart |
| [Area Effect Powerup](../../reference/powerups.md#area-effect-powerup) | A field around the kart or on the road |
| [Target Effect Powerup](../../reference/powerups.md#target-effect-powerup) | An effect that hits other karts directly |

Next, you [add a track](track.md).
