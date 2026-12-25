# Add a driver

On this page you build Cubebot, a driver made of cubes. Later you can swap the cubes for a model from Blender or another 3D program.

## Create the folder

In the Project window, open `Packages > First Mod`. Right-click and choose `Create > Folder` to create `Characters`, and create `cubebot` inside it.

## Make the materials

1. In the `cubebot` folder, choose `Create > Rendering > Material` and name it `CubebotBody`.
2. At the top of the Inspector, set Shader to `MHK > Lit`. The game's lighting and weather only work with the MHK shaders.
3. Set Color to orange.
4. Make a second material called `CubebotFace` with a dark colour.

## Build the model

1. Choose `File > New Scene` and create an empty scene. If Unity asks to save the old one, choose `Don't Save`.
2. Choose `GameObject > Create Empty` and name the object `CubebotDriver`. Set its position to 0, 0, 0.
3. Right-click it in the Hierarchy and add these objects from the 3D Object menu. Enter the position and scale in the Inspector, and drag the material from the Project window onto the object.

    | Name | Object | Position | Scale | Material |
    | --- | --- | --- | --- | --- |
    | Body | Cube | 0, 0.35, 0 | 0.6, 0.7, 0.5 | CubebotBody |
    | Head | Cube | 0, 0.95, 0 | 0.7, 0.5, 0.6 | CubebotBody |
    | LeftEye | Sphere | -0.16, 0.98, 0.29 | 0.16, 0.2, 0.08 | CubebotFace |
    | RightEye | Sphere | 0.16, 0.98, 0.29 | 0.16, 0.2, 0.08 | CubebotFace |

4. Remove the Box Collider or Sphere Collider from each of the 4 objects. Right-click the name of the component and choose Remove Component. The kart already has a collider.

![Cubebot in the Scene window](../../img/mod/driver-model.webp)

The driver faces the blue arrow, and its origin is the point that touches the seat. Both are true for every driver model.

## Save it as a prefab

Drag `CubebotDriver` from the Hierarchy into the `cubebot` folder. Unity saves it as a prefab, an object you can use again. You can now delete it from the scene.

## Create the definition

1. In the `cubebot` folder, choose `Create > MHK > Content > Character` and name the asset `cubebot`.
2. The SDK fills in the id and the name, and adds the driver to your content pack.
3. Drag the prefab into Driver Prefab.
4. Set Model Scale to 0.7, so that the driver fits into a kart.
5. Under Default Kart, click the circle and choose `mhk2.kart6`, the yellow kart from Moorhuhn Kart 2.

![The definition of Cubebot](../../img/mod/driver-definition.webp){ width="380" }

You can use content from the 4 Moorhuhn Kart mods anywhere a field asks for a definition. If a player has turned that mod off, the driver gets another kart.

## Make the portrait

Choose `MHK > Content > Render Missing Previews, Portraits & Icons`. The SDK takes a picture of the driver and fills in Icon and Portrait. To use your own picture, drag it into Portrait.

## Use your own model

Drag an FBX file into the folder and use it in place of the cubes. Turn it until it faces the blue arrow, and set the materials to `MHK > Lit`. If it has animations, add them under [Animations](../../reference/definitions.md#character-definition).

Next, you [add a powerup](powerup.md).
