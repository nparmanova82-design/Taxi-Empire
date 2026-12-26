"""Draws the white HUD icons used by the Unity interface (Assets/Art/UI)."""
import math
import os

from PIL import Image, ImageDraw, ImageFont

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "TaxiEmpire3D", "Assets", "Art", "UI")
SIZE, SS = 256, 4
S = SIZE * SS
W = (255, 255, 255, 255)
CLEAR = (0, 0, 0, 0)


def canvas():
    img = Image.new("RGBA", (S, S), (255, 255, 255, 0))
    return img, ImageDraw.Draw(img)


def u(*values):
    return [v * S / 100 for v in values]


def save(name, img, size=SIZE):
    # Keep RGB white everywhere so edges never darken when filtered.
    alpha = img.getchannel("A").resize((size, size), Image.LANCZOS)
    out = Image.new("RGBA", (size, size), (255, 255, 255, 0))
    out.putalpha(alpha)
    out.save(os.path.join(OUT, name + ".png"))


def thick(d, pts, width):
    flat = [(x * S / 100, y * S / 100) for x, y in pts]
    w = width * S / 100
    d.line(flat, fill=W, width=int(w), joint="curve")
    for x, y in flat:
        d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=W)


def circle():
    img, d = canvas()
    d.ellipse(u(1, 1, 99, 99), fill=W)
    save("circle", img)


def ring():
    img, d = canvas()
    d.ellipse(u(1, 1, 99, 99), fill=W)
    d.ellipse(u(9, 9, 91, 91), fill=CLEAR)
    save("ring", img)


def panel():
    img, d = canvas()
    d.rounded_rectangle(u(0, 0, 100, 100), radius=S * 0.30, fill=W)
    save("panel", img, 96)


def wheel():
    img, d = canvas()
    d.ellipse(u(2, 2, 98, 98), fill=W)
    d.ellipse(u(13, 13, 87, 87), fill=CLEAR)
    d.rectangle(u(10, 44, 90, 56), fill=W)
    d.polygon(u(43, 52, 57, 52, 60, 90, 40, 90), fill=W)
    d.ellipse(u(35, 35, 65, 65), fill=W)
    d.rectangle(u(48, 3, 52, 12), fill=CLEAR)
    save("wheel", img)


def pedal(name, box, ribs):
    img, d = canvas()
    d.rounded_rectangle(u(*box), radius=S * 0.09, fill=W)
    x0, y0, x1, y1 = box
    for k in range(ribs):
        y = y0 + (y1 - y0) * (k + 1) / (ribs + 1)
        d.rounded_rectangle(u(x0 + 9, y - 2.2, x1 - 9, y + 2.2), radius=S * 0.02, fill=CLEAR)
    save(name, img)


def arrow():
    img, d = canvas()
    d.polygon(u(12, 50, 52, 14, 52, 36, 88, 36, 88, 64, 52, 64, 52, 86), fill=W)
    save("arrow_left", img)


def camera():
    img, d = canvas()
    d.rounded_rectangle(u(10, 30, 90, 80), radius=S * 0.08, fill=W)
    d.polygon(u(34, 31, 41, 19, 59, 19, 66, 31), fill=W)
    d.ellipse(u(33, 38, 67, 72), fill=CLEAR)
    d.ellipse(u(40, 45, 60, 65), fill=W)
    save("camera", img)


def headlight():
    img, d = canvas()
    d.pieslice(u(26, 20, 94, 80), 270, 90, fill=W)
    d.rectangle(u(52, 20, 60.5, 80), fill=W)
    for y in (27, 42, 57, 72):
        thick(d, ((12, y + 5), (42, y - 1)), 6)
    save("headlight", img)


def handbrake():
    img, d = canvas()
    d.ellipse(u(20, 20, 80, 80), fill=W)
    d.ellipse(u(27, 27, 73, 73), fill=CLEAR)
    d.arc(u(6, 12, 94, 88), 130, 230, fill=W, width=int(S * 0.065))
    d.arc(u(6, 12, 94, 88), -50, 50, fill=W, width=int(S * 0.065))
    thick(d, ((50, 37), (50, 54)), 7)
    d.ellipse(u(45.5, 59, 54.5, 68), fill=W)
    save("handbrake", img)


def horn():
    img, d = canvas()
    d.polygon(u(14, 42, 34, 42, 62, 20, 62, 80, 34, 58, 14, 58), fill=W)
    for r in (14, 27):
        d.arc(u(62 - r, 50 - r, 62 + r, 50 + r), -48, 48, fill=W, width=int(S * 0.055))
    save("horn", img)


def pause():
    img, d = canvas()
    for x in (28, 57):
        d.rounded_rectangle(u(x, 22, x + 15, 78), radius=S * 0.03, fill=W)
    save("pause", img)


def wiper():
    img, d = canvas()
    d.pieslice(u(-6, 18, 106, 130), 215, 325, fill=W)
    d.pieslice(u(22, 46, 78, 102), 200, 340, fill=CLEAR)
    d.line(u(50, 80, 22, 36), fill=CLEAR, width=int(S * 0.05))
    thick(d, ((50, 84), (74, 46)), 6)
    save("wiper", img)


def window():
    img, d = canvas()
    d.polygon(u(10, 52, 34, 14, 88, 14, 88, 52), fill=W)
    d.polygon(u(23, 46, 38, 21, 80, 21, 80, 46), fill=CLEAR)
    d.rectangle(u(10, 52, 88, 60), fill=W)
    thick(d, ((49, 66), (49, 86)), 6)
    thick(d, ((38, 77), (49, 88), (60, 77)), 6)
    save("window", img)


def fuel():
    img, d = canvas()
    d.rounded_rectangle(u(18, 12, 60, 88), radius=S * 0.05, fill=W)
    d.rounded_rectangle(u(26, 21, 52, 42), radius=S * 0.02, fill=CLEAR)
    thick(d, ((62, 52), (71, 54), (73, 74), (81, 76), (83, 60), (83, 38), (70, 24)), 6)
    save("fuel", img)


def sun():
    img, d = canvas()
    d.ellipse(u(31, 31, 69, 69), fill=W)
    for k in range(8):
        a = math.pi / 4 * k
        thick(d, ((50 + 28 * math.cos(a), 50 + 28 * math.sin(a)), (50 + 39 * math.cos(a), 50 + 39 * math.sin(a))), 6)
    save("weather_clear", img)


def cloud_shape(d, y=0):
    d.ellipse(u(12, 42 + y, 48, 74 + y), fill=W)
    d.ellipse(u(28, 24 + y, 70, 66 + y), fill=W)
    d.ellipse(u(54, 38 + y, 90, 74 + y), fill=W)
    d.rectangle(u(30, 50 + y, 72, 74 + y), fill=W)


def weather():
    img, d = canvas()
    cloud_shape(d)
    save("weather_cloudy", img)
    img, d = canvas()
    cloud_shape(d, -12)
    for x in (30, 50, 70):
        thick(d, ((x, 70), (x - 7, 88)), 5.5)
    save("weather_rain", img)
    img, d = canvas()
    for k, (x0, x1) in enumerate(((20, 74), (12, 88), (24, 92), (16, 70))):
        thick(d, ((x0, 24 + 17 * k), (x1, 24 + 17 * k)), 7)
    save("weather_fog", img)


def star():
    img, d = canvas()
    pts = []
    for k in range(10):
        r, a = (44 if k % 2 == 0 else 18.5), math.pi * (k / 5 - 0.5)
        pts += [50 + r * math.cos(a), 52 + r * math.sin(a)]
    d.polygon(u(*pts), fill=W)
    save("star", img)


def pin():
    img, d = canvas()
    d.ellipse(u(22, 8, 78, 64), fill=W)
    d.polygon(u(25, 48, 75, 48, 50, 94), fill=W)
    d.ellipse(u(38, 24, 62, 48), fill=CLEAR)
    save("pin", img)


def person():
    img, d = canvas()
    d.ellipse(u(34, 10, 66, 42), fill=W)
    d.rounded_rectangle(u(22, 47, 78, 100), radius=S * 0.2, fill=W)
    d.rectangle(u(0, 90, 100, 100), fill=CLEAR)
    save("person", img)


def arrows():
    img, d = canvas()
    d.polygon(u(50, 6, 86, 92, 50, 74, 14, 92), fill=W)
    save("nav_marker", img)
    img, d = canvas()
    thick(d, ((50, 90), (50, 30)), 13)
    d.polygon(u(50, 4, 78, 42, 22, 42), fill=W)
    save("nav_straight", img)
    img, d = canvas()
    thick(d, ((30, 90), (30, 48), (38, 38), (62, 38)), 13)
    d.polygon(u(96, 38, 60, 10, 60, 66), fill=W)
    save("nav_right", img)
    save("nav_left", img.transpose(Image.FLIP_LEFT_RIGHT))
    img, d = canvas()
    d.arc(u(24, 14, 76, 66), 180, 360, fill=W, width=int(S * 0.13))
    thick(d, ((69.5, 40), (69.5, 90)), 13)
    d.polygon(u(30.5, 82, 6, 46, 55, 46), fill=W)
    save("nav_uturn", img)


def wrench():
    img, d = canvas()
    thick(d, ((24, 78), (62, 38)), 15)
    d.ellipse(u(50, 10, 92, 52), fill=W)
    d.polygon(u(71, 31, 78, 2, 100, 22), fill=CLEAR)
    d.ellipse(u(62, 22, 80, 40), fill=CLEAR)
    save("wrench", img)


def order_list():
    img, d = canvas()
    for y in (26, 50, 74):
        d.ellipse(u(12, y - 6, 24, y + 6), fill=W)
        thick(d, ((36, y), (84, y)), 9)
    save("list", img)


def clock():
    img, d = canvas()
    d.ellipse(u(10, 10, 90, 90), fill=W)
    d.ellipse(u(19, 19, 81, 81), fill=CLEAR)
    thick(d, ((50, 50), (50, 29)), 7)
    thick(d, ((50, 50), (65, 58)), 7)
    save("clock", img)


def square():
    img, d = canvas()
    d.rectangle(u(0, 0, 100, 100), fill=W)
    save("square", img, 32)


FONT = next(f for f in (r"C:\Windows\Fonts\bahnschrift.ttf", r"C:\Windows\Fonts\arialbd.ttf") if os.path.exists(f))


def dial(name, top, step, minor, red_from=None, label=1.0, unit=""):
    """Instrument face: 0 at 225 degrees, the maximum at -45 degrees (clockwise sweep of 270)."""
    size = 512
    n = size * 3
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    c, r = n / 2, n * 0.485
    d.ellipse((c - r, c - r, c + r, c + r), fill=(14, 15, 18, 255), outline=(120, 124, 132, 255), width=int(n * 0.012))
    d.ellipse((c - r * 0.60, c - r * 0.60, c + r * 0.60, c + r * 0.60), outline=(44, 48, 56, 255), width=int(n * 0.005))
    font = ImageFont.truetype(FONT, int(n * 0.074))
    count = round(top / minor)
    for k in range(count + 1):
        value = k * minor
        a = math.radians(225 - 270 * value / top)
        major = abs(value / step - round(value / step)) < 1e-6
        hot = red_from is not None and value >= red_from - 1e-6
        color = (255, 74, 48, 255) if hot else (240, 244, 250, 255)
        r0, r1 = r * (0.82 if major else 0.89), r * 0.955
        d.line((c + r0 * math.cos(a), c - r0 * math.sin(a), c + r1 * math.cos(a), c - r1 * math.sin(a)), fill=color,
               width=int(n * (0.012 if major else 0.005)))
        if major:
            text = str(round(value * label))
            x0, y0, x1, y1 = d.textbbox((0, 0), text, font=font)
            x, y = c + r * 0.68 * math.cos(a), c - r * 0.68 * math.sin(a)
            d.text((x - (x0 + x1) / 2, y - (y0 + y1) / 2), text, font=font, fill=color)
    small = ImageFont.truetype(FONT, int(n * 0.05))
    x0, y0, x1, y1 = d.textbbox((0, 0), unit, font=small)
    d.text((c - (x0 + x1) / 2, c - r * 0.36 - (y0 + y1) / 2), unit, font=small, fill=(150, 158, 172, 255))
    img.resize((size, size), Image.LANCZOS).save(os.path.join(OUT, name + ".png"))


def needle():
    img, d = canvas()  # pivot is the centre of the image, the tip points up
    d.polygon(u(48.7, 8, 51.3, 8, 52.6, 60, 47.4, 60), fill=W)
    d.ellipse(u(43, 43, 57, 57), fill=W)
    save("needle", img, 512)


def car():
    img, d = canvas()
    d.rounded_rectangle(u(6, 46, 94, 72), radius=S * 0.07, fill=W)
    d.polygon(u(24, 48, 34, 26, 66, 26, 78, 48), fill=W)
    d.polygon(u(31, 46, 38, 31, 48, 31, 48, 46), fill=CLEAR)
    d.polygon(u(52, 46, 52, 31, 63, 31, 71, 46), fill=CLEAR)
    for x in (27, 73):
        d.ellipse(u(x - 13, 59, x + 13, 85), fill=CLEAR)
        d.ellipse(u(x - 9.5, 62.5, x + 9.5, 81.5), fill=W)
    save("car", img)


def trophy():
    img, d = canvas()
    d.pieslice(u(24, -4, 76, 60), 0, 180, fill=W)
    d.rectangle(u(24, 8, 76, 28), fill=W)
    for x0 in (8, 70):
        d.ellipse(u(x0, 12, x0 + 22, 40), outline=W, width=int(S * 0.05))
    d.rectangle(u(45, 58, 55, 76), fill=W)
    d.rounded_rectangle(u(30, 76, 70, 90), radius=S * 0.03, fill=W)
    save("trophy", img)



def gift():
    img, d = canvas()
    d.rounded_rectangle(u(14, 42, 86, 90), radius=S * 0.04, fill=W)
    d.rounded_rectangle(u(8, 28, 92, 44), radius=S * 0.03, fill=W)
    d.rectangle(u(45, 28, 55, 90), fill=CLEAR)
    d.rectangle(u(14, 44, 86, 48), fill=CLEAR)
    d.ellipse(u(24, 8, 50, 30), fill=W)
    d.ellipse(u(31, 14, 45, 25), fill=CLEAR)
    d.ellipse(u(50, 8, 76, 30), fill=W)
    d.ellipse(u(55, 14, 69, 25), fill=CLEAR)
    save("gift", img)


def radio():
    img, d = canvas()
    d.rounded_rectangle(u(30, 26, 70, 94), radius=S * 0.07, fill=W)
    thick(d, ((38, 26), (38, 6)), 7)
    d.rounded_rectangle(u(38, 34, 62, 52), radius=S * 0.02, fill=CLEAR)
    for y in (62, 72, 82):
        thick(d, ((40, y), (60, y)), 3.5)
    for k, r in enumerate((18, 28)):
        d.arc(u(50 - r - 20, 36 - r, 50 + r + 20, 36 + r), -40, 40, fill=W, width=int(S * 0.04))
    save("radio", img)


def mic():
    img, d = canvas()
    d.rounded_rectangle(u(36, 6, 64, 60), radius=S * 0.14, fill=W)
    d.arc(u(22, 26, 78, 72), 0, 180, fill=W, width=int(S * 0.07))
    thick(d, ((50, 72), (50, 88)), 7)
    thick(d, ((34, 90), (66, 90)), 7)
    save("mic", img)


def snow():
    img, d = canvas()
    for k in range(3):
        a = math.pi / 3 * k
        dx, dy = 40 * math.cos(a), 40 * math.sin(a)
        thick(d, ((50 - dx, 50 - dy), (50 + dx, 50 + dy)), 7)
        for sgn in (-1, 1):
            bx, by = 50 + sgn * dx * 0.62, 50 + sgn * dy * 0.62
            for b in (-1, 1):
                ang = a + b * math.pi / 4 + (0 if sgn > 0 else math.pi)
                thick(d, ((bx, by), (bx + 13 * math.cos(ang), by + 13 * math.sin(ang))), 6)
    save("weather_snow", img)


def map_icon():
    img, d = canvas()
    d.polygon(u(8, 22, 34, 12, 66, 24, 92, 14, 92, 80, 66, 90, 34, 78, 8, 88), fill=W)
    d.polygon(u(36, 20, 64, 31, 64, 82, 36, 71), fill=CLEAR)
    d.polygon(u(39, 25, 61, 34, 61, 77, 39, 68), fill=W)
    save("map", img)


def places():
    # train: the railway station
    img, d = canvas()
    d.rounded_rectangle(u(22, 8, 78, 74), radius=S * 0.12, fill=W)
    d.rounded_rectangle(u(30, 18, 70, 42), radius=S * 0.03, fill=CLEAR)
    d.ellipse(u(30, 54, 40, 64), fill=CLEAR)
    d.ellipse(u(60, 54, 70, 64), fill=CLEAR)
    thick(d, ((32, 78), (22, 94)), 6)
    thick(d, ((68, 78), (78, 94)), 6)
    save("place_station", img)
    # shopping bag: the mall
    img, d = canvas()
    d.rounded_rectangle(u(16, 32, 84, 92), radius=S * 0.05, fill=W)
    d.arc(u(32, 10, 68, 50), 180, 360, fill=W, width=int(S * 0.07))
    d.ellipse(u(32, 42, 40, 50), fill=CLEAR)
    d.ellipse(u(60, 42, 68, 50), fill=CLEAR)
    save("place_mall", img)
    # bed: the hotel
    img, d = canvas()
    d.rectangle(u(8, 22, 18, 86), fill=W)
    d.rectangle(u(8, 58, 92, 72), fill=W)
    d.rectangle(u(82, 58, 92, 86), fill=W)
    d.ellipse(u(22, 38, 40, 56), fill=W)
    d.rounded_rectangle(u(44, 40, 92, 58), radius=S * 0.05, fill=W)
    save("place_hotel", img)
    # tree: the park
    img, d = canvas()
    d.ellipse(u(20, 6, 80, 62), fill=W)
    d.ellipse(u(12, 30, 52, 70), fill=W)
    d.ellipse(u(48, 30, 88, 70), fill=W)
    d.rectangle(u(44, 60, 56, 94), fill=W)
    save("place_park", img)
    # tent: the camp in the mountains
    img, d = canvas()
    d.polygon(u(50, 12, 96, 88, 4, 88), fill=W)
    d.polygon(u(50, 44, 66, 88, 34, 88), fill=CLEAR)
    thick(d, ((50, 14), (58, 4)), 5)
    thick(d, ((50, 14), (42, 4)), 5)
    save("place_camp", img)
    # a bus from the side: bus stops
    img, d = canvas()
    d.rounded_rectangle(u(4, 20, 96, 74), radius=S * 0.09, fill=W)
    for x in (12, 33, 54):
        d.rounded_rectangle(u(x, 30, x + 16, 48), radius=S * 0.02, fill=CLEAR)
    d.rounded_rectangle(u(75, 30, 90, 48), radius=S * 0.02, fill=CLEAR)
    for x in (26, 74):
        d.ellipse(u(x - 12, 62, x + 12, 86), fill=CLEAR)
        d.ellipse(u(x - 9, 65, x + 9, 83), fill=W)
    save("place_bus", img)
    # office tower
    img, d = canvas()
    d.rectangle(u(24, 6, 76, 94), fill=W)
    for y in (16, 32, 48, 64):
        for x in (32, 54):
            d.rectangle(u(x, y, x + 14, y + 9), fill=CLEAR)
    d.rectangle(u(43, 78, 57, 94), fill=CLEAR)
    save("place_office", img)
    # taxi sign: the taxi rank
    img, d = canvas()
    d.polygon(u(6, 56, 18, 34, 82, 34, 94, 56), fill=W)
    d.rounded_rectangle(u(4, 54, 96, 78), radius=S * 0.05, fill=W)
    d.ellipse(u(14, 70, 32, 88), fill=W)
    d.ellipse(u(68, 70, 86, 88), fill=W)
    d.rounded_rectangle(u(36, 14, 64, 32), radius=S * 0.03, fill=W)
    d.polygon(u(24, 38, 48, 38, 48, 54, 16, 54), fill=CLEAR)
    d.polygon(u(52, 38, 76, 38, 84, 54, 52, 54), fill=CLEAR)
    save("place_taxi", img)
    # note: concerts and the stadium
    img, d = canvas()
    d.polygon(u(36, 14, 88, 4, 88, 18, 36, 28), fill=W)
    d.rectangle(u(36, 14, 44, 76), fill=W)
    d.rectangle(u(80, 6, 88, 66), fill=W)
    d.ellipse(u(14, 64, 44, 88), fill=W)
    d.ellipse(u(58, 54, 88, 78), fill=W)
    save("music", img)


def check():
    img, d = canvas()
    thick(d, ((18, 52), (40, 74), (82, 28)), 13)
    save("check", img)


def cross():
    img, d = canvas()
    thick(d, ((22, 22), (78, 78)), 12)
    thick(d, ((78, 22), (22, 78)), 12)
    save("close", img)


def hazard():
    img, d = canvas()
    for size, width in ((40, 9), (17, 8)):
        pts = [(50 + size * math.sin(a), 57 - size * math.cos(a)) for a in (2 * math.pi * k / 3 for k in range(4))]
        thick(d, pts, width)
    save("hazard", img)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    circle(), ring(), panel(), wheel(), arrow(), camera(), headlight(), handbrake(), horn(), pause()
    wiper(), window(), fuel(), sun(), weather(), star(), pin(), person(), arrows(), wrench(), order_list(), clock(), square(), needle()
    car(), trophy(), gift(), radio(), mic(), snow(), map_icon(), places(), cross(), check(), hazard()
    dial("dial_speed", 200, 20, 10, unit="km/h")
    dial("dial_rpm", 7, 1, 0.5, red_from=6, unit="x1000 rpm")
    pedal("gas", (33, 8, 67, 92), 5)
    pedal("brake", (12, 25, 88, 75), 3)
    print(len([f for f in os.listdir(OUT) if f.endswith(".png")]), "files in", os.path.normpath(OUT))
