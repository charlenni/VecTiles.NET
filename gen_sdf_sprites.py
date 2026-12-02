#!/usr/bin/env python3
"""Generate a MapLibre SDF sprite atlas from an existing sprite atlas.

Reads osm-liberty.png/.json (and @2x), converts every icon's alpha
coverage into a signed distance field using the MapLibre GL JS SDF
convention (symbol_sdf.fragment.glsl):

    dist (in sprite px, positive inside) = texture.a * 8 - 6
    => texture value = 0.75 + dist / 8   (edge at 0.75 == 192/255,
    saturating at +2 px inside and -6 px outside)

The distance field is stored in BOTH the RGB and the alpha channel
(grayscale, opaque) so that MapLibre (samples .a) and VecTiles.NET
(copies gray to alpha) both work.

Icons are re-packed with a margin (default 10 px at 1x, 20 px at 2x)
around every glyph so halos of several pixels stay representable.
Icon names are kept identical to the source atlas; entries get
"sdf": true.

Usage: python3 gen_sdf_sprites.py <sprites_dir> <out_dir>
"""

import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

INF = 1e12


def edt_1d(f):
    """Felzenszwalb 1D squared distance transform."""
    n = len(f)
    d = np.empty(n)
    v = np.zeros(n, dtype=np.int64)
    z = np.empty(n + 1)
    k = 0
    z[0] = -INF
    z[1] = INF
    for q in range(1, n):
        s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2.0 * q - 2.0 * v[k])
        while s <= z[k]:
            k -= 1
            s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2.0 * q - 2.0 * v[k])
        k += 1
        v[k] = q
        z[k] = s
        z[k + 1] = INF
    k = 0
    for q in range(n):
        while z[k + 1] < q:
            k += 1
        d[q] = (q - v[k]) ** 2 + f[v[k]]
    return d


def edt_2d(seed):
    """Squared euclidean distance of every cell to the nearest seed cell."""
    h, w = seed.shape
    f = np.where(seed, 0.0, INF)
    for y in range(h):
        f[y, :] = edt_1d(f[y, :])
    out = np.empty((h, w))
    for x in range(w):
        out[:, x] = edt_1d(f[:, x])
    return np.sqrt(out)


def sdf_encode(coverage, margin):
    """Convert a coverage field (0..1) to MapLibre SDF bytes with margin."""
    mask = coverage >= 0.5
    h, w = mask.shape
    padded = np.zeros((h + 2 * margin, w + 2 * margin), dtype=bool)
    padded[margin:margin + h, margin:margin + w] = mask

    d_in = edt_2d(~padded) - 0.5        # distance to nearest outside pixel
    d_out = edt_2d(padded) - 0.5        # distance to nearest inside pixel
    dist = np.where(padded, d_in, -d_out)

    val = np.clip(0.75 + dist / 8.0, 0.0, 1.0)
    return np.round(val * 255.0).astype(np.uint8)


def icon_coverage(icon):
    """Coverage field of an icon: grayscale first, then SDF.

    The icons of the atlas are two-colored (a colored shape with a light
    symbol on top, or the reverse). The icon is converted to grayscale
    (luminance) and split into two classes at the middle of its luminance
    range: the majority class becomes the shape of the distance field, the
    minority class becomes holes, so the icon keeps its inner structure
    instead of collapsing to a solid blob. The outer silhouette stays on the
    alpha edge; a single-colored icon keeps its full alpha mask.
    """
    alpha = icon[:, :, 3] / 255.0
    lum = (0.299 * icon[:, :, 0] + 0.587 * icon[:, :, 1] +
           0.114 * icon[:, :, 2]) / 255.0

    opaque = alpha >= 0.5
    if not opaque.any():
        return np.zeros_like(alpha)

    lums = lum[opaque]
    low, high = np.percentile(lums, 10), np.percentile(lums, 90)
    if high - low < 0.3:
        return alpha  # single color: plain silhouette

    middle = (low + high) / 2.0
    dark = opaque & (lum <= middle)
    light = opaque & (lum > middle)
    coverage = np.zeros_like(alpha)

    if dark.sum() >= light.sum():
        # dark class is the shape, light class becomes holes that fade
        # towards the light end of the range
        coverage[dark] = alpha[dark]
        weight = np.clip(1.0 - (lum[light] - middle) / (1.0 - middle), 0.0, 1.0)
        coverage[light] = alpha[light] * weight
    else:
        # light class is the shape, dark class becomes holes
        coverage[light] = alpha[light]
        weight = np.clip((lum[dark] - low) / max(middle - low, 1e-6), 0.0, 1.0)
        coverage[dark] = alpha[dark] * weight

    return coverage


def shelf_pack(cells, margin):
    """Shelf-pack cells ((w, h) incl. margin) in order."""
    total_w = sum(w for w, _ in cells) + margin * (len(cells) + 1)
    shelf_h = max(h for _, h in cells)
    width = int(np.ceil(np.sqrt(total_w * shelf_h * 1.2))) + 2 * margin
    layout = []
    x, y, shelf_max = margin, margin, 0
    for cw, ch in cells:
        if x + cw + margin > width:
            y += shelf_max + margin
            x = margin
            shelf_max = 0
        layout.append((x, y, cw, ch))
        shelf_max = max(shelf_max, ch)
        x += cw + margin
    height = y + shelf_max + margin
    return layout, width, height


def convert(src_png, src_json, out_png, out_json, margin, pixel_ratio):
    sheet = Image.open(src_png).convert("RGBA")
    data = np.asarray(sheet)
    desc = json.loads(Path(src_json).read_text())

    names = list(desc)
    cells = []
    for name in names:
        e = desc[name]
        x, y, w, h = e["x"], e["y"], e["width"], e["height"]
        coverage = icon_coverage(data[y:y + h, x:x + w])
        cells.append(sdf_encode(coverage, margin))

    sizes = [(c.shape[1], c.shape[0]) for c in cells]
    layout, width, height = shelf_pack(sizes, margin)

    out = np.zeros((height, width, 4), dtype=np.uint8)
    out[:, :, 3] = 255  # opaque everywhere; distance lives in RGB and alpha

    new_desc = {}
    for (x, y, cw, ch), name, sdf in zip(layout, names, cells):
        out[y:y + ch, x:x + cw, 0] = sdf
        out[y:y + ch, x:x + cw, 1] = sdf
        out[y:y + ch, x:x + cw, 2] = sdf
        out[y:y + ch, x:x + cw, 3] = sdf
        new_desc[name] = {
            "x": x, "y": y, "width": cw, "height": ch,
            "pixelRatio": pixel_ratio, "sdf": True,
        }

    Image.fromarray(out, "RGBA").save(out_png)
    Path(out_json).write_text(json.dumps(new_desc, sort_keys=True, separators=(",", ":")))
    print(f"{Path(out_png).name}: {width}x{height}, {len(new_desc)} icons, margin {margin}")


def main():
    sprites_dir = Path(sys.argv[1])
    out_dir = Path(sys.argv[2])
    out_dir.mkdir(parents=True, exist_ok=True)
    for src, margin, ratio, suffix in [
        ("osm-liberty.json", 10, 1, "osm-liberty"),
        ("osm-liberty@2x.json", 20, 2, "osm-liberty@2x"),
    ]:
        convert(
            sprites_dir / (suffix + ".png"),
            sprites_dir / src,
            out_dir / (suffix + ".png"),
            out_dir / src,
            margin,
            ratio,
        )


if __name__ == "__main__":
    main()
