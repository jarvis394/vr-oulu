# Cupola panorama and floating equipment

The Unity lobby uses the transparent 8K panorama with a separate normal and LED map. The six pieces of equipment use one mesh each and share the CrewEquipment material. Their motion is relative to the panorama center. The material uses the lobby center and forward axis to dim the equipment toward the rear wall.

## Rebuild equipment

Run these commands from the Unity project root with Blender, Node.js, librsvg and DejaVu Sans installed.

```sh
blender -b --factory-startup --python-exit-code 1 -P Blender/crew.py
node Blender/crew-atlas.mjs
```

The first command writes six OBJ files to `Assets/Spacewalk/Models/Crew`. The second draws the shared 2048 × 2048 texture in `Assets/Spacewalk/Textures/T_CrewEquipment.png`. Keep the Unity meta files so references survive reimport. Tile indices in the mesh generator start at the upper left and run across each row. The shader uses these indices to select metal, glass and display finishes.

## Panorama source geometry

The Blender dome and plate atlas remain as source artwork. Unity no longer imports the separate baked dome. The historical bake script targets the retired mesh format.

## Regenerate geometry

The following command **overwrites Cupola.blend** from the parametric source. Back up hand edits first.

```sh
blender -b --factory-startup --python-exit-code 1 -P Blender/cupola.py
```

The plate atlas is included. To change it, run `python3 Blender/plates.py` with NumPy, Pillow and DejaVu Sans Condensed Bold installed.

## Device checks

The Mobile URP asset requests 1.0 render scale and 4× MSAA across the project. Verify stereo edges, sustained frame time and temperature on target hardware in both the lobby and EVA. If the device is bandwidth limited, try 2× MSAA first.
