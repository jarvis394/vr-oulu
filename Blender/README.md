# Cupola

[Day](../docs/screenshots/cupola-day.jpg) · [Window detail](../docs/screenshots/cupola-detail.jpg) · [Night](../docs/screenshots/cupola-night.jpg)

The screenshots are Unity Editor renders from the lobby seat using the Mobile quality profile and a separate camera, with no runtime menus. The night check rotates the directional sun by 180 degrees.

## Edit and rebake

Open `Cupola.blend` in Blender 5.3. The viewport starts at the player camera. The Earth sphere and rear cabin are lighting proxies. Unity supplies the rotating planet and the rest of the cabin. The dome fits the existing lobby and is not dimensioned from engineering drawings.

Edit the window, strut or pad meshes in place. Keep their `cupola_surface` property, the first UV layer and the Principled materials. UVs at zero select surface grain. Nonzero V selects a label on the atlas. Apply any modifiers before exporting. Save the Blender file in Object Mode. From the Unity project root run

```sh
blender -b Blender/Cupola.blend --python-exit-code 1 -P Blender/bake.py
```

This joins the tagged meshes in memory, bakes diffuse illumination twice with Cycles and replaces `Assets/Spacewalk/Models/ObservationDome.cupola`. Unity imports it as a static mesh through `CupolaImporter.cs`. Keep the asset's meta file. The scene and its builder both reference the same asset. Use `CUPOLA_SAMPLES=8` for a draft. The default is 128.

The Unity shader blends the Earth pass using the orbital sun direction. The cabin pass stays on. Reflections approximate the planetary disc and strip lights per eye. Adjust Cabin exposure and Earth bounce on `M_ObservationDome`. Moving the lobby relative to Earth requires updating the proxy position in Blender and the disc direction in `Cupola.shader`.

## Regenerate geometry

The following command **overwrites Cupola.blend** from the parametric source. Back up hand edits first. Run the bake again afterward.

```sh
blender -b --factory-startup --python-exit-code 1 -P Blender/cupola.py
```

The plate atlas is included. To change it, run `python3 Blender/plates.py` with NumPy, Pillow and DejaVu Sans Condensed Bold installed.

## Device checks

The Mobile URP asset requests 1.0 render scale and 4× MSAA across the project. Verify stereo edges, sustained frame time and temperature on target hardware in both the lobby and EVA. If the device is bandwidth limited, try 2× MSAA first.
