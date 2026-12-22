# Copyright (C) 2026 Niclas Rogulski. All rights reserved.
# SPDX-License-Identifier: MPL-2.0
"""Renders the Microsoft Store art in store/ from the app's own window captures.

Captures come from a Debug build: create LocalState/capture, open the settings window, and the app renders
the window (active/paused) and the tray menu in light and dark into that folder. Then:  python build/render_store_art.py <capture folder>
Needs Microsoft Edge and Pillow. No trademarked imagery: the art uses only BlueGuard's own logo and UI.
"""
import os
import pathlib
import subprocess
import sys
import tempfile

from PIL import Image

REPO = pathlib.Path(__file__).resolve().parents[1]
OUT = REPO / "store"
LOGO = REPO / "BlueGuard" / "Assets" / "Source" / "badge.svg"
EDGE = pathlib.Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")) / "Microsoft/Edge/Application/msedge.exe"

# Captures are 3x renders of the 420px-wide window at 125% display scale.
CAPTURE_SCALE = 3.75

CSS = """
* { margin: 0; box-sizing: border-box; }
body { width: %(w)dpx; height: %(h)dpx; overflow: hidden; position: relative; color: #fff;
  font-family: "Segoe UI Variable Display", "Segoe UI Variable", "Segoe UI", sans-serif;
  background:
    radial-gradient(%(g1)s, rgba(37,183,255,.38), transparent 62%%),
    radial-gradient(%(g2)s, rgba(6,84,232,.55), transparent 60%%),
    linear-gradient(155deg, #061538 0%%, #0A2A6E 52%%, #0C46B0 100%%); }
.waves { position: absolute; border-radius: 50%%; border: 2px solid rgba(255,255,255,.07); transform: translate(-50%%,-50%%); }
.brand { display: flex; align-items: center; gap: 24px; font-size: 44px; font-weight: 600; letter-spacing: -.5px; }
.brand img { height: 84px; }
h1 { font-size: 112px; line-height: 1.02; font-weight: 600; letter-spacing: -2.5px; margin: 56px 0 36px; }
p { font-size: 42px; line-height: 1.38; color: rgba(255,255,255,.80); font-weight: 400; }
.win { position: absolute; border-radius: 14px; overflow: hidden;
  box-shadow: 0 50px 140px rgba(0,8,40,.55), 0 0 0 1.5px rgba(255,255,255,.10); }
.win img { display: block; width: 100%%; }
.menu { position: absolute; filter: drop-shadow(0 30px 60px rgba(0,8,40,.6)); }
.status { display: flex; flex-direction: column; align-items: center; gap: 28px; font-size: 44px; font-weight: 600; }
.status img { width: 300px; }
"""


def waves(cx, cy, radii):
    return "".join(f'<div class="waves" style="left:{cx}px;top:{cy}px;width:{2*r}px;height:{2*r}px"></div>' for r in radii)


def window(capture, x, y, height, crop=None):
    """One window capture, title bar and Close button included."""
    img = Image.open(capture).convert("RGBA")
    if crop:
        img = img.crop(crop)
    img = img.crop(img.getchannel("A").getbbox())
    width = round(img.width * height / img.height)
    path = pathlib.Path(tempfile.gettempdir()) / f"bg_crop_{pathlib.Path(capture).stem}_{bool(crop)}.png"
    img.save(path)
    return (f'<div class="win" style="left:{x}px;top:{y}px;width:{width}px">'
            f'<img src="{path.as_uri()}"></div>')


def menu(capture, x, y, width):
    """A tray menu capture; it carries its own rounded border."""
    return f'<img class="menu" src="{pathlib.Path(capture).as_uri()}" style="left:{x}px;top:{y}px;width:{width}px">'


def cards(capture):
    """Top and bottom pixel rows of each settings card, found by its lighter fill in a dark capture."""
    img = Image.open(capture).convert("L")
    column = [img.getpixel((90, y)) > 38 for y in range(img.height)]
    runs, start = [], None
    for y, on in enumerate(column + [False]):
        if on and start is None:
            start = y
        elif not on and start is not None:
            if y - start > 100:  # skip the title bar's controls
                runs.append((start, y))
            start = None
    return runs


def page(w, h, body, g1="1300px 1000px at 80% 38%", g2="1100px 800px at 0% 100%"):
    return (f"<html><head><style>{CSS % {'w': w, 'h': h, 'g1': g1, 'g2': g2}}</style></head>"
            f"<body>{body}</body></html>")


def render(html, w, h, name):
    with tempfile.TemporaryDirectory() as tmp:
        src = pathlib.Path(tmp) / "art.html"
        src.write_text(html, encoding="utf-8")
        png = pathlib.Path(tmp) / "art.png"
        subprocess.run([str(EDGE), "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
                        f"--window-size={w},{h}", f"--screenshot={png}", src.as_uri()], check=True, capture_output=True)
        Image.open(png).convert("RGB").save(OUT / name, optimize=True)
    print("wrote", name)


def screenshot(n, title, text, windows):
    logo = LOGO.as_uri()
    body = (waves(1810, 720, [420, 620, 820, 1020]) +
            f'<div style="position:absolute;left:170px;top:0;bottom:0;width:980px;display:flex;flex-direction:column;justify-content:center">'
            f'<div class="brand"><img src="{logo}">BlueGuard</div><h1>{title}</h1><p>{text}</p></div>' + windows)
    render(page(2560, 1440, body), 2560, 1440, f"Screenshot-{n}.png")


def main(captures):
    c = pathlib.Path(captures)
    OUT.mkdir(exist_ok=True)

    # The tray menu with Pause open, cascading left the way it does from the taskbar corner.
    scale = 780 / Image.open(c / "tray-dark.png").width
    screenshot(1, "Everything<br>from the tray.",
               "Pause, resume or switch each radio from the notification area. Middle-click the icon "
               "or press Ctrl+Alt+B to turn protection on or off.",
               menu(c / "tray-pause-dark.png", 1320, 380 - round(6 * scale), round(Image.open(c / "tray-pause-dark.png").width * scale)) +
               menu(c / "tray-dark.png", 1320 + round(Image.open(c / "tray-pause-dark.png").width * scale) + 10, 380, 780))
    status = "".join(f'<div class="status"><img src="{(REPO / "BlueGuard/Assets/Status" / f"{icon}.png").as_uri()}">{label}</div>'
                     for icon, label in [("Active", "Protected"), ("Paused", "Paused"), ("Off", "Off"), ("Alert", "Needs attention")])
    screenshot(2, "Status at<br>a glance.",
               "The tray and taskbar icons show whether your radios are protected, paused, off or need you.",
               f'<div style="position:absolute;left:1340px;top:250px;width:1000px;display:grid;'
               f'grid-template-columns:1fr 1fr;row-gap:90px">{status}</div>')
    # The Behavior card, close up: its header and all its rows.
    top, bottom = cards(c / "active-dark.png")[1]
    behavior = (0, top - round(46 * CAPTURE_SCALE), Image.open(c / "active-dark.png").width, bottom + round(16 * CAPTURE_SCALE))
    screenshot(3, "Knows when to<br>step aside.",
               "Airplane mode is always respected, Energy Saver can pause protection to save battery, "
               "and notifications are up to you.",
               window(c / "active-dark.png", 1260, 260, 920, crop=behavior))
    screenshot(4, "Made for<br>Windows 11.",
               "Mica, light and dark themes, in seven languages. Pause each radio on its own, for as long as you need.",
               window(c / "paused-light.png", 1200, 260, 900) +
               window(c / "active-dark.png", 1760, 150, 1140))

    logo = LOGO.as_uri()
    tagline = "Keeps your radios switched on."
    render(page(2160, 2160, waves(1080, 900, [520, 720, 920, 1120]) +
                f'<img src="{logo}" style="position:absolute;left:670px;top:420px;width:820px">'
                f'<div style="position:absolute;left:0;right:0;top:1500px;text-align:center">'
                f'<div style="font-size:190px;font-weight:600;letter-spacing:-4px">BlueGuard</div>'
                f'<p style="font-size:64px;margin-top:20px">{tagline}</p></div>',
                g1="1300px 1100px at 50% 42%", g2="1400px 900px at 50% 110%"), 2160, 2160, "BoxArt-2160x2160.png")
    render(page(1440, 2160, waves(720, 860, [420, 580, 740, 900]) +
                f'<img src="{logo}" style="position:absolute;left:390px;top:470px;width:660px">'
                f'<div style="position:absolute;left:0;right:0;top:1400px;text-align:center">'
                f'<div style="font-size:160px;font-weight:600;letter-spacing:-3px">BlueGuard</div>'
                f'<p style="font-size:54px;margin-top:20px">{tagline}</p></div>',
                g1="1100px 1100px at 50% 40%", g2="1200px 900px at 50% 110%"), 1440, 2160, "PosterArt-1440x2160.png")
    # The Store lays its title over the lower left, so that area stays quiet and wordless.
    render(page(3840, 2160, waves(2760, 980, [640, 900, 1160, 1420, 1680]) +
                f'<img src="{logo}" style="position:absolute;left:2250px;top:390px;width:1020px">',
                g1="2000px 1500px at 72% 45%", g2="2200px 1400px at 0% 110%"), 3840, 2160, "SuperHeroArt-3840x2160.png")

    # Store logos: the mark alone on transparent, as the app tiles use it, at each tile size.
    icon = Image.open(REPO / "BlueGuard" / "Assets" / "Logo" / "Square44x44Logo.targetsize-256.png").convert("RGBA")
    for size in (300, 150, 71):
        canvas = Image.new("RGBA", (size, size))
        side = round(size * 0.88)
        canvas.alpha_composite(icon.resize((side, side), Image.LANCZOS), ((size - side) // 2, (size - side) // 2))
        canvas.save(OUT / f"Square{size}x{size}Logo.png")
        print(f"wrote Square{size}x{size}Logo.png")


if __name__ == "__main__":
    main(sys.argv[1])
