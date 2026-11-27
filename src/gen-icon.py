# Generate the sticky-note application icon (multi-size .ico).
# Run with the bundled Python:  python src/gen-icon.py
import sys
from PIL import Image, ImageDraw

S = 1024
OUT_ICO = "src/app.ico"
OUT_PNG = "src/icon-preview.png"


def make_note(size=S):
    top = (255, 240, 186)
    bottom = (240, 172, 86)

    # vertical gradient
    grad = Image.new("RGB", (1, size))
    gd = ImageDraw.Draw(grad)
    for y in range(size):
        t = y / (size - 1)
        gd.point(
            (0, y),
            fill=tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)),
        )
    grad = grad.resize((size, size), Image.BILINEAR)

    inset = int(size * 0.055)
    cut = int(size * 0.27)

    mask = Image.new("L", (size, size), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle(
        [inset, inset, size - inset, size - inset],
        radius=int(size * 0.18),
        fill=255,
    )
    # remove the folded-away corner
    md.polygon(
        [
            (size - inset - cut, size - inset + 4),
            (size - inset + 4, size - inset + 4),
            (size - inset + 4, size - inset - cut),
        ],
        fill=0,
    )

    note = grad.convert("RGBA")
    note.putalpha(mask)

    overlay = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    ax, ay = size - inset - cut, size - inset
    bx, by = size - inset, size - inset - cut
    cx, cy = size - inset - cut, size - inset - cut
    od.polygon([(ax, ay), (bx, by), (cx, cy)], fill=(255, 247, 214, 235))
    od.line(
        [(ax, ay), (bx, by)],
        fill=(196, 120, 48, 170),
        width=max(2, int(size * 0.011)),
    )
    note = Image.alpha_composite(note, overlay)

    check = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    cd = ImageDraw.Draw(check)
    w = int(size * 0.078)
    p1 = (0.335 * size, 0.515 * size)
    p2 = (0.455 * size, 0.645 * size)
    p3 = (0.685 * size, 0.375 * size)
    cd.line([p1, p2, p3], fill=(61, 50, 36, 255), width=w, joint="curve")
    r = w // 2
    for p in (p1, p3):
        cd.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=(61, 50, 36, 255))
    note = Image.alpha_composite(note, check)
    return note


def main():
    note = make_note(S)
    sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    note.resize((256, 256), Image.LANCZOS).save(OUT_PNG)
    note.save(OUT_ICO, sizes=sizes)
    print("wrote", OUT_ICO, "and", OUT_PNG)


if __name__ == "__main__":
    main()
