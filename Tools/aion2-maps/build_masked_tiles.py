"""Builds the client's ground tiles of a world map with the game's OWN land mask: python3 build_masked_tiles.py <key> <base dump dir> <base prefix> <masked dump dir> <masked prefix> <grid> <out maps dir>

The game ships next to every world map `<Map>_<RR>_<CC>` a `<Map>_Masked_<RR>_<CC>` texture: white where the map has land, black for the sea (2048 px per tile). The old tiles guessed the
land from the colours (build_maptiles.py: sea mist = bluish grey) and cut away real land that looks grey-blue (the ruins and gorges of Altgard). This writes `<col>_<row>.jpg` (colour, the sea in the
dark sea colour) and `<col>_<row>_a.png` (the mask at half the tile size) exactly like export_client_maps.py; the road tiles `_p.png` are not touched.
Dump the textures with `Tools/aion2-icons` Extract: `dump <out> "WorldMap/<Map>/Res/<Map>_0"` and `... "<Map>_Masked"`.
"""
import io
import os
import struct
import sys

from PIL import Image, ImageFilter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))


def dds(w, h, fc, data):
    hdr = struct.pack('<4sIIIIIII44sII4sIIIII', b'DDS ', 124, 0x81007, h, w, len(data), 0, 1, b'\0' * 44, 32, 4, fc, 0, 0, 0, 0, 0)
    return hdr + struct.pack('<IIIII', 0x1000, 0, 0, 0, 0) + data


def load(path, seam_fix):
    d = open(path, 'rb').read()
    i = d.rfind(b'PF_')
    j = d.find(b'\0', i)
    fmt = d[i:j].decode()
    w, h, _ = struct.unpack('<iii', d[i - 16:i - 4])
    bpp = 0.5 if fmt == 'PF_DXT1' else 1.0
    fc = b'DXT1' if fmt == 'PF_DXT1' else b'DXT5'
    ub = path[:-7] + '.ubulk'
    if os.path.exists(ub):
        data = open(ub, 'rb').read()
        dim = w
        while dim > 4 and int(dim * dim * bpp) > len(data):
            dim //= 2
        data = data[:int(dim * dim * bpp)]
        w = h = dim
    else:
        n = int(w * h * bpp)
        data = d[len(d) - n - 12:len(d) - 12]
    im = Image.open(io.BytesIO(dds(w, h, fc, data))).convert('RGB')
    if seam_fix:
        # the last columns of a colour tile are a bright strip in the client data (a seam in the assembled map): repeat the column before them
        px = im.load()
        n = 8 if w >= 2048 else 4
        jumps = sum(1 for y in range(0, h, 8) if abs(sum(px[w - n, y]) - sum(px[w - n - 1, y])) > 150 and abs(sum(px[w - n + 1, y]) - sum(px[w - n, y])) < 60)
        if jumps > 0.4 * (h / 8):
            im.paste(im.crop((w - n - 1, 0, w - n, h)).resize((n, h)), (w - n, 0))
    return im


def main():
    key, base_dir, base_prefix, mask_dir, mask_prefix, grid, out = sys.argv[1:8]
    grid = int(grid)
    dest = os.path.join(out, key)
    os.makedirs(dest, exist_ok=True)
    kept = 0
    for col in range(grid):
        for row in range(grid):
            mp = os.path.join(mask_dir, f"{mask_prefix}_{col:02d}_{row:02d}.uasset")
            bp = os.path.join(base_dir, f"{base_prefix}_{col:02d}_{row:02d}.uasset")
            if not (os.path.exists(mp) and os.path.exists(bp)):
                continue
            color = load(bp, True)
            t = color.size[0]
            mask = load(mp, False).convert('L').resize((t, t), Image.BILINEAR)
            mask = mask.point(lambda v: 255 if v > 127 else 0).filter(ImageFilter.GaussianBlur(max(1.0, t / 700)))
            if mask.getbbox() is None or mask.getextrema()[1] < 64:
                for name in (f"{col}_{row}.jpg", f"{col}_{row}_a.png"):
                    p = os.path.join(dest, name)
                    if os.path.exists(p):
                        os.remove(p)
                continue
            rgb = Image.new('RGB', color.size, (30, 40, 44))
            rgb.paste(color, mask=mask)
            rgb.save(os.path.join(dest, f"{col}_{row}.jpg"), 'JPEG', quality=82, optimize=True)
            mask.resize((t // 2, t // 2), Image.BILINEAR).save(os.path.join(dest, f"{col}_{row}_a.png"), optimize=True)
            kept += 1
    print(key, kept, "tiles with land")


if __name__ == "__main__":
    main()
