"""Number plates, the line displays of the buses and the signs of the filling station, drawn as small atlases.
Run: python tools/make_signs.py"""
import os
import random

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Textures")
FONT = os.path.join(ROOT, "TaxiEmpire3D", "Assets", "Art", "Fonts", "LiberationSans.ttf")


def font(size):
    return ImageFont.truetype(FONT, size)


def words(d, box, text, size, fill, bold=0, anchor="mm"):
    x0, y0, x1, y1 = box
    f = font(size)
    while d.textlength(text, font=f) > (x1 - x0) and size > 8:
        size -= 1
        f = font(size)
    x = {"m": (x0 + x1) / 2, "l": x0, "r": x1}[anchor[0]]
    d.text((x, (y0 + y1) / 2), text, font=f, fill=fill, anchor=anchor, stroke_width=bold, stroke_fill=fill)


def plates():
    """2 columns and 8 rows of plates of the Uzbek kind; every plate fills the upper 110 of the 128 lines of its cell."""
    random.seed(12)
    im = Image.new("RGB", (1024, 1024), (236, 236, 232))
    d = ImageDraw.Draw(im)
    letters = "ABCDEFGHJKLMNOPQRSTUVXYZ"
    for k in range(16):
        x, y = k % 2 * 512, k // 2 * 128
        d.rounded_rectangle((x + 4, y + 4, x + 507, y + 105), 12, outline=(20, 20, 22), width=4)
        region = random.choice(("01", "01", "01", "10", "10", "30", "60", "70", "80"))
        words(d, (x + 14, y + 8, x + 100, y + 104), region, 70, (14, 14, 16), 2)
        d.line((x + 108, y + 6, x + 108, y + 104), fill=(20, 20, 22), width=4)
        number = "%s %03d %s%s" % (random.choice(letters), random.randint(1, 999), random.choice(letters), random.choice(letters))
        words(d, (x + 118, y + 8, x + 442, y + 104), number, 82, (14, 14, 16), 2)
        for i, c in enumerate(((0, 135, 190), (245, 245, 245), (40, 150, 70))):   # the flag
            d.rectangle((x + 452, y + 24 + i * 11, x + 494, y + 34 + i * 11), fill=c)
        words(d, (x + 450, y + 64, x + 496, y + 96), "UZ", 30, (0, 90, 150), 1)
    im.save(os.path.join(OUT, "plates_c.png"))


LINES = (("12", "MARKAZ - CHILONZOR"), ("51", "YUNUSOBOD - VOKZAL"), ("67", "SERGELI - BOZOR"), ("93", "STADION - DARYO"))


def bus_lines():
    """Rows of light-emitting diodes: on the left the number of the line, on the right number and way."""
    im = Image.new("RGB", (1024, 512), (4, 4, 5))
    for row, (number, way) in enumerate(LINES):
        for x0, w, text in ((0, 256, number), (256, 768, number + "  " + way)):
            small = Image.new("L", (w // 6, 128 // 6), 0)
            sd = ImageDraw.Draw(small)
            size = 21 if x0 == 0 else 17
            f = font(size)
            while sd.textlength(text, font=f) > small.width - 2:
                size -= 1
                f = font(size)
            sd.fontmode = "1"
            sd.text((small.width / 2, small.height / 2), text, font=f, fill=255, anchor="mm", stroke_width=0)
            d = ImageDraw.Draw(im)
            for i in range(small.width):
                for j in range(small.height):
                    on = small.getpixel((i, j)) > 100
                    cx, cy = x0 + i * 6 + 3, row * 128 + j * 6 + 4
                    d.ellipse((cx - 2, cy - 2, cx + 2, cy + 2), fill=(255, 150, 24) if on else (20, 14, 8))
    for part in ("c", "e"):
        im.save(os.path.join(OUT, "busline_%s.png" % part))


FUELS = (("AI-80", "8 200", (90, 90, 96)), ("AI-92", "11 500", (24, 120, 60)), ("AI-95", "13 900", (20, 70, 160)), ("DT", "12 300", (190, 130, 10)))


def station():
    """1024 x 1024: price board 0..512 x 0..640, pump display 512..1024 x 0..256, shop sign 0..1024 x 640..768,
    canopy sign 0..1024 x 768..896, pump numbers 1-4 in a row from 896, till screen 512..768 x 256..448, posters beside it."""
    im = Image.new("RGB", (1024, 1024), (10, 60, 34))
    d = ImageDraw.Draw(im)
    words(d, (20, 10, 492, 110), "NUR OIL", 92, (255, 255, 255), 2)
    for k, (name, price, colour) in enumerate(FUELS):
        y = 122 + k * 128
        d.rounded_rectangle((14, y, 498, y + 116), 14, fill=(8, 9, 11))
        d.rounded_rectangle((24, y + 14, 200, y + 102), 10, fill=colour)
        words(d, (30, y + 14, 194, y + 102), name, 54, (255, 255, 255), 1)
        words(d, (214, y + 8, 484, y + 108), price, 80, (255, 70, 40), 2)
    d.rectangle((512, 0, 1023, 255), fill=(16, 18, 20))
    for k, (name, value) in enumerate((("SO'M", "345 000"), ("LITR", "30.00"), ("NARX", "11 500"))):
        y = 10 + k * 80
        d.rounded_rectangle((524, y, 1012, y + 72), 8, fill=(176, 190, 170))
        words(d, (534, y, 640, y + 72), name, 34, (20, 26, 20), 0, "lm")
        words(d, (650, y, 1000, y + 72), value, 62, (12, 16, 12), 1, "rm")
    d.rectangle((0, 640, 1023, 767), fill=(12, 96, 52))
    words(d, (30, 640, 994, 768), "MARKET  24/7   QAHVA  -  NON  -  SUV", 84, (255, 255, 255), 2)
    d.rectangle((0, 768, 1023, 895), fill=(12, 96, 52))
    words(d, (30, 768, 994, 896), "NUR OIL", 104, (255, 255, 255), 3)
    for k in range(4):
        d.rectangle((k * 128, 896, k * 128 + 127, 1023), fill=(12, 96, 52))
        words(d, (k * 128, 896, k * 128 + 128, 1024), str(k + 1), 104, (255, 255, 255), 3)
    d.rectangle((512, 256, 767, 447), fill=(228, 234, 240))
    d.rectangle((512, 256, 767, 290), fill=(30, 90, 170))
    for k in range(4):
        d.rectangle((524, 302 + k * 24, 660, 314 + k * 24), fill=(120, 130, 142))
        d.rectangle((700, 302 + k * 24, 754, 314 + k * 24), fill=(60, 70, 82))
    d.rectangle((524, 408, 754, 438), fill=(40, 160, 80))
    d.rectangle((768, 256, 1023, 639), fill=(196, 40, 34))
    words(d, (780, 270, 1012, 340), "HOT-DOG", 60, (255, 255, 255), 2)
    d.rounded_rectangle((800, 400, 992, 470), 34, fill=(226, 164, 84))
    d.rounded_rectangle((788, 418, 1004, 446), 14, fill=(150, 52, 30))
    d.line([(800 + i * 16, 424 + (i % 2) * 14) for i in range(13)], fill=(250, 210, 40), width=7)
    words(d, (780, 520, 1012, 620), "15 000", 66, (255, 230, 60), 2)
    d.rectangle((512, 448, 767, 639), fill=(240, 236, 226))
    words(d, (520, 456, 760, 520), "OCHIQ", 60, (12, 96, 52), 2)
    words(d, (520, 540, 760, 620), "24 soat", 50, (60, 60, 60), 1)
    for part in ("c", "e"):
        im.save(os.path.join(OUT, "fuelsigns_%s.png" % part))


plates()
bus_lines()
station()
print("plates, bus lines, station signs")
