<p align="center">
  <img src="Assets/Spacewalk/Textures/AppIcon.png" alt="Spacewalk App Icon" width="160" />
</p>

<h1 align="center">Spacewalk</h1>

<p align="center">
  A Unity VR spacewalk experience built for the <strong>VR Systems and Humans</strong> course at the <strong>University of Oulu</strong>.
</p>

## Features

- **Co-op LAN Multiplayer** — Host or join rooms over local Wi-Fi with asymmetric **Holder** (steady loose parts) and **Wrench** (twist head to tighten) roles.
- **Solo & Free Roam Modes** — Complete EVA missions alongside an AI crewmate or explore the ISS freely.
- **EVA Repair Missions** — Thermal hull patching, coolant valve repairs, solar panel maintenance, and comms dish alignment under oxygen limits and orbital debris hazards.
- **ISS Cupola Lobby & Orbit Controls** — Interactive launcher inside the Cupola with adjustable orbital time speed (`1x`, `4x`, `16x`, `Skip 12h`) and spacecraft info boards.
- **Mobile VR (Google Cardboard)** — Gaze-and-head-tilt controls, handrail traversal, diegetic visor/wrist HUD, and QR code calibration.
- **Bilingual UI** — English (`EN`) and Finnish (`FI`) localization.

## Android display calibration

Before putting the phone in the viewer, use [Emilia Pyyny-Polat’s DPI calibration tool](https://github.com/epyyny/Cardboard-Calibration-Tool) on both startup screens. Follow the card diagram and use the plus and minus buttons to align the red line with the card edge. Tap **DONE** after each axis. Spacewalk then starts in VR. The QR scanner configures the Cardboard viewer separately.

Android builds require Landscape Right and OpenGLES3 only. Keep `Ruler_Scene_xdpi`, `Ruler_Scene_ydpi`, and `SpacewalkEVA` at build indices 0, 1, and 2. Open `SpacewalkEVA` directly for desktop preview.

## Screenshots

<p align="center">
  <img src="docs/earth/Cupola-aurora.png" alt="ISS Cupola & Northern Aurora" width="100%" />
</p>

| Cupola Lobby | Multiplayer Role Selection |
| :---: | :---: |
| <img src="docs/screenshots/cupola-lobby.jpg" alt="Cupola Lobby" width="100%" /> | <img src="docs/screenshots/multiplayer-roles.jpg" alt="Multiplayer Role Selection" width="100%" /> |

| ISS Exterior & Earth Orbit | EVA Hull Repair & HUD |
| :---: | :---: |
| <img src="docs/screenshots/eva-orbit.jpg" alt="ISS Exterior & Earth Orbit" width="100%" /> | <img src="docs/screenshots/eva-repair.jpg" alt="EVA Hull Repair & HUD" width="100%" /> |
