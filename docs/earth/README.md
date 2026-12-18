# Earth rendering

These 1600 × 900 previews were rendered in Unity 6000.7.0f1 using the SpacewalkEVA Earth, directional sun and skybox with the station hidden. Camera direction, Earth rotation, cloud rotation and sun angle were selected for inspection. The previews illustrate lighting conditions during a pass. They are not headset captures.

[Italy at dawn](Italy-dawn.png) · [Eastern China at dawn](China-dawn.png) · [Himalayas](Himalayas.png) · [Northern aurora](Cupola-aurora.png) · [Sunset glow](Sunset.png)

## Orbit and auroras

The station follows a circular eastbound ground track with a 51.6° inclination and a 92-minute period at 1×, based on the [NASA station orbit tutorial](https://eol.jsc.nasa.gov/Tools/orbitTutorial.htm). Earth spins under the ground track. The starting view over Italy is staged, and the simulation does not follow live ISS telemetry.

Each approach to high latitudes has a short simulated aurora event. Daylight and the angle to the horizon can hide it. From the opening view, look just above the horizon toward the right side of the central window. The first event peaks about 2 minutes 3 seconds after startup at 1×, or 7.7 seconds at 16× if selected immediately. Its full fade lasts about 49 seconds at 1× or 3 seconds at 16×. [Cupola view during the first pass](Cupola-aurora.png)

## Map credits

- Daytime land and topography come from NASA Earth Observatory’s [Blue Marble Next Generation, August 2004](https://science.nasa.gov/earth/earth-observatory/blue-marble-next-generation/base-topography/), 21600 × 10800.
- Night lighting uses NASA Earth Observatory’s [Black Marble 2016](https://science.nasa.gov/earth/earth-observatory/earth-at-night/maps/), 13500 × 6750.
- The weather, terrain normals and water mask are the project’s existing 8192 × 4096 maps. Weather moves independently of the surface. It is not a live forecast.
- T_OrbitalDetail is a repeating linear data texture. Red contains fine ridges, green shapes cloud turbulence and blue distributes simulated light sources within the mapped urban areas. Individual lights and small ridges are illustrative.

## Tuning

Use M_Earth_Surface for terrain relief, ocean glint and city brightness. M_Earth_Clouds controls fine weather detail and cloud shadowing. M_Earth_Atmosphere controls the horizon bands. M_PolarAurora controls curtain brightness and color. The scene builder sets material defaults in SpacewalkProjectBuilder.cs when regenerating the scene.

The desktop editor imported day and night to 16384 × 8192 with 15 mip levels. Android caps both at 8192 and the terrain normal and water maps at 4096. Including mipmaps, the six maps use approximately 67 MiB at ASTC 6×6 on supported Android devices. This is a texture storage estimate, excluding driver overhead. Check performance on the target headset.
