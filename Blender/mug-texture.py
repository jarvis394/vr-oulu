"""Generate Assets/Spacewalk/Textures/T_OuluMug.png from Blender/oulu-logo.png.

Run from the Unity project root:
    python3 Blender/mug-texture.py
"""
from math import pi
from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter

TEX_W, TEX_H = 2048, 1024
WALL_BAND_H = 768  # Top 75% of texture -> V in [0.25, 1.0]

R_OUT_MM = 47.0
WALL_H_MM = 102.0  # y in [-51, +51] mm
LOGO_H_MM = 74.0

OUTER_WHITE = (247, 247, 245)
INNER_WHITE = (234, 234, 231)
FOOT_CERAMIC = (222, 218, 210)


def main():
    logo_path = Path("Blender/oulu-logo.png")
    out_path = Path("Assets/Spacewalk/Textures/T_OuluMug.png")

    logo = Image.open(logo_path).convert("RGB")
    src_w, src_h = logo.size

    circumference_mm = 2.0 * pi * R_OUT_MM
    logo_w_mm = LOGO_H_MM * (src_w / src_h)

    logo_w_px = round(logo_w_mm / circumference_mm * TEX_W)
    logo_h_px = round(LOGO_H_MM / WALL_H_MM * WALL_BAND_H)

    # Upscale cleanly and apply subtle sharpening for crisp logo edges.
    logo_resized = logo.resize((logo_w_px, logo_h_px), Image.Resampling.LANCZOS)
    logo_resized = logo_resized.filter(ImageFilter.UnsharpMask(radius=1.2, percent=115, threshold=2))

    tex = np.empty((TEX_H, TEX_W, 3), dtype=np.uint8)
    # Top band (outer cylindrical wall)
    tex[:WALL_BAND_H, :, :] = OUTER_WHITE
    # Bottom strip: glazed outer/handle, slightly shaded interior, unglazed foot ring
    x1 = round(TEX_W * 0.36)
    x2 = round(TEX_W * 0.68)
    tex[WALL_BAND_H:, :x1, :] = OUTER_WHITE
    tex[WALL_BAND_H:, x1:x2, :] = INNER_WHITE
    tex[WALL_BAND_H:, x2:, :] = FOOT_CERAMIC

    # Multiply-blend logo onto the ceramic white so white background is completely seamless.
    logo_arr = np.asarray(logo_resized, dtype=np.float32) / 255.0
    base_rgb = np.array(OUTER_WHITE, dtype=np.float32)
    blended = np.clip(np.round(logo_arr * base_rgb), 0, 255).astype(np.uint8)

    x0 = (TEX_W - logo_w_px) // 2
    y0 = (WALL_BAND_H - logo_h_px) // 2
    tex[y0 : y0 + logo_h_px, x0 : x0 + logo_w_px, :] = blended

    out_path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(tex, mode="RGB").save(out_path, optimize=True)
    print(f"Wrote {out_path} ({TEX_W}x{TEX_H}), logo={logo_w_px}x{logo_h_px}px at ({x0},{y0})")


if __name__ == "__main__":
    main()
