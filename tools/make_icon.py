"""Draws src/icon.ico and pictures/icon.png: a yellow square with a comma, because everything happens after the comma. Needs Pillow."""

from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent


def draw(size: int) -> Image.Image:
    big = size * 8
    image = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    pen = ImageDraw.Draw(image)
    u = big / 30
    pen.rounded_rectangle((0, 0, big - 1, big - 1), radius=8.1 * u, fill="#FFD60A")
    ink = "#17181C"
    # The comma: a dot, and a tail made of a curve from the dot's right side down to the left.
    def curve(a, b, c, d, steps=60):
        for i in range(steps + 1):
            t = i / steps
            yield tuple(((1 - t) ** 3 * a[k] + 3 * (1 - t) ** 2 * t * b[k] + 3 * (1 - t) * t ** 2 * c[k] + t ** 3 * d[k]) * u for k in (0, 1))
    pen.ellipse(((10.3 * u), (8.9 * u), (19.3 * u), (17.9 * u)), fill=ink)
    tail = [*curve((14.6, 17.8), (14.2, 19.9), (13, 21.5), (10.9, 22.7)), *curve((12.2, 24.6), (16.6, 22.4), (19.4, 18.6), (19.3, 13.4))]
    pen.polygon(tail, fill=ink)
    return image.resize((size, size), Image.LANCZOS)


sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [draw(s) for s in sizes]
images[-1].save(ROOT / "src" / "icon.ico", sizes=[(s, s) for s in sizes], append_images=images[:-1])
draw(512).save(ROOT / "pictures" / "icon.png")
