"""Generate the shared window ID and surface detail atlas with Pillow and NumPy."""
import numpy as np
from PIL import Image, ImageFont, ImageDraw

pixels = np.random.default_rng(7).normal(126,21,(1024,512))
pixels[::4] += 14
pixels[:,::4] -= 9
atlas = Image.fromarray(pixels.clip(0,255).astype('uint8')).convert('RGB')
draw = ImageDraw.Draw(atlas)
for i,text in enumerate([f'CUP1   W{n}' for n in range(1,8)]+
                        ['Scratch Pane','PANE   •   INTERIOR','HOLD','A','B','C','D']):
    top = i*64
    draw.rectangle((0,top,511,top+63),'#edece5')
    font = ImageFont.truetype('/usr/share/fonts/TTF/DejaVuSansCondensed-Bold.ttf',46)
    draw.text((256,top+31),text,font=font,fill='#16191f',anchor='mm')
atlas.save("Assets/Spacewalk/Textures/T_CupolaPlates.png")
