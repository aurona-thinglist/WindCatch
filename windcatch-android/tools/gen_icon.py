from PIL import Image, ImageDraw

SIZE = 1024
ARROW_SCALE = 0.88
C1 = (45, 140, 240)
C2 = (38, 205, 164)


def gradient(size):
    img = Image.new("RGB", (size, size))
    pixels = img.load()
    denom = max(1, (size - 1) * 2)
    for y in range(size):
        for x in range(size):
            f = (x + y) / denom
            pixels[x, y] = (
                round(C1[0] + (C2[0] - C1[0]) * f),
                round(C1[1] + (C2[1] - C1[1]) * f),
                round(C1[2] + (C2[2] - C1[2]) * f),
            )
    return img


def draw_arrow(draw, color=(255, 255, 255, 255)):
    draw.rounded_rectangle([488, 205, 536, 440], radius=24, fill=color)
    draw.polygon([(300, 410), (724, 410), (512, 670)], fill=color)
    draw.rounded_rectangle([312, 720, 712, 768], radius=24, fill=color)


def scaled_arrow():
    full = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    draw_arrow(ImageDraw.Draw(full))
    size = round(SIZE * ARROW_SCALE)
    small = full.resize((size, size), Image.Resampling.LANCZOS)
    arrow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    offset = (SIZE - size) // 2
    arrow.alpha_composite(small, (offset, offset))
    return arrow


def main():
    base = gradient(SIZE).convert("RGBA")
    arrow = scaled_arrow()
    composite = Image.alpha_composite(base, arrow)

    out = "app/res"
    import os
    os.makedirs(os.path.join(out, "drawable-xxxhdpi"), exist_ok=True)
    os.makedirs(os.path.join(out, "mipmap-xxxhdpi"), exist_ok=True)
    os.makedirs(os.path.join(out, "mipmap-anydpi-v26"), exist_ok=True)

    base.resize((432, 432), Image.Resampling.LANCZOS).save(
        os.path.join(out, "drawable-xxxhdpi", "ic_launcher_background.png")
    )
    arrow.resize((432, 432), Image.Resampling.LANCZOS).save(
        os.path.join(out, "drawable-xxxhdpi", "ic_launcher_foreground.png")
    )
    composite.resize((192, 192), Image.Resampling.LANCZOS).save(
        os.path.join(out, "mipmap-xxxhdpi", "ic_launcher.png")
    )

    round_image = composite.resize((192, 192), Image.Resampling.LANCZOS)
    mask = Image.new("L", (192, 192), 0)
    ImageDraw.Draw(mask).ellipse([0, 0, 191, 191], fill=255)
    round_image.putalpha(mask)
    round_image.save(os.path.join(out, "mipmap-xxxhdpi", "ic_launcher_round.png"))

    adaptive = """<?xml version="1.0" encoding="utf-8"?>
<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
    <background android:drawable="@drawable/ic_launcher_background" />
    <foreground android:drawable="@drawable/ic_launcher_foreground" />
</adaptive-icon>
"""
    for name in ("ic_launcher.xml", "ic_launcher_round.xml"):
        with open(os.path.join(out, "mipmap-anydpi-v26", name), "w", encoding="utf-8") as f:
            f.write(adaptive)


if __name__ == "__main__":
    main()
