# Hats and back items

A cosmetic is a hat, cape or backpack that every driver can wear. It doesn't affect the race. Players without your mod can still race with you online, but they don't see the item.

## Make the model

The model faces the blue arrow (+Z), and the green arrow (+Y) points up. The origin decides where it sits:

| Slot | Origin |
| --- | --- |
| Hat | The middle of the bottom, which touches the top of the head |
| Body | The top front edge, which touches the back of the neck |

The game measures the head and back of every driver and scales the item to fit. You don't need to set anything per driver.

## Add it to the mod

1. Save the model as a prefab with `MHK > Lit` materials.
2. Create a folder `Cosmetics`, choose `Create > MHK > Content > Cosmetic` and give the asset a name.
3. Set Slot and Prefab.
4. Set Fit Width to the width of the head or back that you made the model for, in metres.
5. Choose `MHK > Content > Render Missing Previews, Portraits & Icons` to make the icon.

If a helmet should sit lower, set a negative Y in Offset.

## Let players choose the colour

With Tintable turned on, the colour the player picks is multiplied with the colours of the model. Paint those parts white.

Some parts may need to keep their colour, such as a gem or a strap. Give them their own material, add a Cosmetic Item component to the prefab and put the material in its Keep Color list.

## Make a cape

You don't need a model for a cape. Create an empty prefab, add `MHK > Karts and Cosmetics > Cosmetic Cloth` and give its Mesh Renderer a material. The component creates the cloth and moves it with the wind. You can change its width and length.

## Lock it behind an achievement

Create an achievement with `Create > MHK > Content > Achievement`. Its goal is described in the [reference](../reference/definitions.md#achievement-definition). Then enter its id in Unlock Achievement. If the field is empty, everybody can wear the item from the start.
