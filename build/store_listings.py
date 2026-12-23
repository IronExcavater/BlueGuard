# Copyright (C) 2026 Niclas Rogulski. All rights reserved.
# SPDX-License-Identifier: MPL-2.0
"""Builds the Microsoft Store listings, text and art, for every language in store/listings/<code>.toml.

    python build/store_listings.py check                   validate the listings and the app's strings
    python build/store_listings.py art [codes]             render the art into artifacts/store/listings
    python build/store_listings.py import <exported.csv>   write the CSV beside it, for Partner Center

To add a language: add BlueGuard/Strings/<language>/Resources.resw and store/listings/<code>.toml. "{languages}"
in a listing becomes the number of languages, and the art's status labels come from the app's own strings.

To publish: build/Capture-StoreScreens.ps1, then art. In Partner Center choose Export listings, run import on
that file, then Import listings > Import folder on artifacts/store/listings. The export supplies field IDs and
anything not managed here, so those are kept.

The art needs Pillow and Google Chrome or Microsoft Edge. It uses only BlueGuard's own logo and UI, no trademarked imagery.
"""
import csv
import html
import os
import pathlib
import re
import subprocess
import sys
import tempfile
import threading
import tomllib
import xml.etree.ElementTree as ET
from concurrent.futures import ThreadPoolExecutor

REPO = pathlib.Path(__file__).resolve().parents[1]
LISTINGS = REPO / "store" / "listings"
STRINGS = REPO / "BlueGuard" / "Strings"
CAPTURES = REPO / "artifacts" / "store" / "captures"
OUT = REPO / "artifacts" / "store" / "listings"
LOGO = REPO / "BlueGuard" / "Assets" / "Source" / "badge.svg"
PROGRAMS = [pathlib.Path(os.environ.get(v, d)) for v, d in (("ProgramFiles", r"C:\Program Files"), ("ProgramFiles(x86)", r"C:\Program Files (x86)"))]
BROWSERS = [p / b for b in ("Google/Chrome/Application/chrome.exe", "Microsoft/Edge/Application/msedge.exe") for p in PROGRAMS]

# The Windows UI font for each script Segoe UI doesn't cover.
FONTS = {"ja": "Yu Gothic UI", "ko": "Malgun Gothic", "zh-hans": "Microsoft YaHei UI", "zh-hant": "Microsoft JhengHei UI",
         "hi": "Nirmala UI"}
# Scripts with marks above or below the line, or joined letters, get more line height and no tightened spacing.
TALL = ("ar", "hi", "vi")

ART = {f"DesktopScreenshot{n}": f"Screenshot-{n}.png" for n in range(1, 5)} | {
    "StoreLogo720x1080": "PosterArt-1440x2160.png", "StoreLogo1080x1080": "BoxArt-2160x2160.png"}
SHARED_ART = {"StoreLogo300x300": "Square300x300Logo.png", "StoreLogoOverride150x150": "Square150x150Logo.png",
              "StoreLogoOverride71x71": "Square71x71Logo.png", "PromoImage1920x1080": "SuperHeroArt-3840x2160.png"}


def language(code):
    """The language of a listing code, without its region: de-de -> de, zh-hans -> zh-hans."""
    return code if len(code.split("-")[-1]) == 4 else code.split("-")[0]


def strings(folder):
    return {d.get("name"): d.findtext("value") for d in ET.parse(folder / "Resources.resw").getroot().iter("data")}


def load():
    """Every listing, with {languages} filled in and the app's strings for its language alongside."""
    files = sorted(LISTINGS.glob("*.toml"))
    count = str(len({language(f.stem) for f in files}))
    app = {f.name.lower(): strings(f) for f in STRINGS.iterdir()}
    listings = {}
    for f in files:
        listing = tomllib.loads(f.read_text(encoding="utf-8").replace("{languages}", count))
        listings[f.stem] = listing | {"strings": app.get(f.stem, {})}
    return listings, app


def check(listings, app):
    """What Partner Center, or a reader in that language, would reject. Returns the problems found."""
    problems = [f"{code}: has app strings but no store/listings/{code}.toml" for code in app.keys() - listings.keys()]
    problems += [f"{code}: has a listing but no app strings" for code in listings.keys() - app.keys()]
    slots = lambda text: sorted(re.findall(r"\{\d\}", text or ""))
    for code, values in app.items():
        for key in app["en-us"].keys() | values.keys():
            if not values.get(key) or slots(values[key]) != slots(app["en-us"].get(key)):
                problems.append(f"{code}: app string {key} is missing or its placeholders differ from en-US")
    for code, listing in listings.items():
        def limit(name, text, most):
            if not 0 < len(text) <= most:
                problems.append(f"{code}: {name} is {len(text)} characters; 1 to {most} allowed")
        limit("tagline", listing["tagline"], 60)
        limit("description", listing["description"], 10000)
        limit("short_description", listing["short_description"], 1000)
        for i, feature in enumerate(listing["features"], 1):
            limit(f"feature {i}", feature, 200)
        for i, shot in enumerate(listing["screenshots"], 1):
            limit(f"caption {i}", shot["caption"], 200)
        terms = listing["search_terms"]
        for term in terms:
            limit(f"search term {term!r}", term, 40)
        if len(terms) > 7 or sum(len(t.split()) for t in terms) > 21:
            problems.append(f"{code}: at most 7 search terms and 21 words in total")
        for name, wanted in (("features", 10), ("screenshots", 4)):
            if len(listing[name]) != wanted:
                problems.append(f"{code}: {len(listing[name])} {name}, not {wanted}")
    return problems


CSS = """
* { margin: 0; box-sizing: border-box; }
html { overflow: hidden; } /* or the body's own clip moves here, and right-to-left overflow shifts the page */
body { width: %(w)dpx; height: %(h)dpx; overflow: hidden; position: relative; color: #fff;
  font-family: "Segoe UI Variable Display", "Segoe UI Variable", "Segoe UI", %(font)s sans-serif; }
/* Positions are inline-start ones, so right-to-left languages mirror the layout; the background flips to match. */
[dir=rtl] body::before { transform: scaleX(-1); }
body::before { content: ""; position: absolute; inset: 0; background:
    radial-gradient(%(g1)s, rgba(37,183,255,.38), transparent 62%%),
    radial-gradient(%(g2)s, rgba(6,84,232,.55), transparent 60%%),
    linear-gradient(155deg, #061538 0%%, #0A2A6E 52%%, #0C46B0 100%%); }
.waves { position: absolute; border-radius: 50%%; border: 2px solid rgba(255,255,255,.07); }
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
:lang(ko) { word-break: keep-all; }
:lang(ja) { word-break: auto-phrase; }
.tall * { letter-spacing: 0 !important; }
.tall h1 { line-height: 1.25; }
"""


def waves(cx, cy, radii):
    return "".join(f'<div class="waves" style="inset-inline-start:{cx-r}px;top:{cy-r}px;width:{2*r}px;height:{2*r}px"></div>' for r in radii)


def window(capture, x, y, height, crop, tmp):
    """One window capture, title bar and Close button included."""
    img = Image.open(capture).convert("RGBA")
    if crop:
        img = img.crop(crop)
    img = img.crop(img.getchannel("A").getbbox())
    width = round(img.width * height / img.height)
    path = tmp / f"{capture.stem}-{bool(crop)}.png"
    img.save(path)
    return (f'<div class="win" style="inset-inline-start:{x}px;top:{y}px;width:{width}px">'
            f'<img src="{path.as_uri()}"></div>')


def menu(capture, x, y, width):
    """A tray menu capture; it carries its own rounded border."""
    return f'<img class="menu" src="{capture.as_uri()}" style="inset-inline-start:{x}px;top:{y}px;width:{width}px">'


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


def render(profiles, name, w, h, body, code="en-us", rtl=False, g1="1300px 1000px at 80% 38%", g2="1100px 800px at 0% 100%"):
    font = f'"{FONTS[language(code)]}",' if language(code) in FONTS else ""
    page = (f'<html lang="{code}" dir="{"rtl" if rtl else "ltr"}"><head><style>'
            f"{CSS % {'w': w, 'h': h, 'g1': g1, 'g2': g2, 'font': font}}</style></head>"
            f'<body class="{"tall" if language(code) in TALL else ""}">{body}</body></html>')
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        src, png = pathlib.Path(tmp) / "art.html", pathlib.Path(tmp) / "art.png"
        src.write_text(page, encoding="utf-8")
        browser = next((b for b in BROWSERS if b.exists()), None) or sys.exit("Install Google Chrome or Microsoft Edge")
        # Each worker has a browser profile of its own, so several can render at once.
        subprocess.run([str(browser), "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
                        f"--user-data-dir={profiles / str(threading.get_ident())}", f"--window-size={w},{h}", f"--screenshot={png}", src.as_uri()],
                       check=True, capture_output=True, timeout=60)
        if not png.exists():
            sys.exit(f"{browser} rendered nothing for {name}")
        (OUT / name).parent.mkdir(parents=True, exist_ok=True)
        Image.open(png).convert("RGB").save(OUT / name)
    print("wrote", name, flush=True)


def localized(code, listing, tmp):
    """Renders for one language, as the arguments of render()."""
    captures, words = CAPTURES / code, listing["strings"]
    rtl = words["FlowDirection"] == "RightToLeft"
    active, paused = captures / "active-dark.png", captures / "paused-light.png"
    logo = LOGO.as_uri()
    text = lambda s: html.escape(s).replace("\n", "<br>")

    # The tray menu with Pause open, cascading away from the taskbar corner. Both menus end where the
    # English ones do and shrink a little where a language needs the room.
    tray, pause = Image.open(captures / "tray-dark.png").width, Image.open(captures / "tray-pause-dark.png").width
    scale = min(780 / 965, 1231 / (tray + pause))
    left = 2481 - round((tray + pause) * scale) - 10
    menus = (menu(captures / "tray-pause-dark.png", left, 380 - round(6 * scale), round(pause * scale)) +
             menu(captures / "tray-dark.png", left + round(pause * scale) + 10, 380, round(tray * scale)))

    status = "".join(f'<div class="status"><img src="{(REPO / "BlueGuard/Assets/Status" / f"{icon}.png").as_uri()}">{text(words[key])}</div>'
                     for icon, key in (("Active", "StatusProtected"), ("Paused", "StatusPausedShort"),
                                       ("Off", "StateOff"), ("Alert", "StatusAttention")))
    badges = (f'<div style="position:absolute;inset-inline-start:1340px;top:250px;width:1000px;display:grid;'
              f'grid-template-columns:1fr 1fr;row-gap:90px;text-align:center">{status}</div>')

    # The Behavior card, close up: its header and all its rows. The window is 420 px wide at any capture scale.
    top, bottom = cards(active)[1]
    width = Image.open(active).width
    behavior = window(active, 1260, 260, 920, (0, top - round(46 * width / 420), width, bottom + round(16 * width / 420)), tmp)
    themes = window(paused, 1200, 260, 900, None, tmp) + window(active, 1760, 150, 1140, None, tmp)

    for n, (shot, picture) in enumerate(zip(listing["screenshots"], (menus, badges, behavior, themes)), 1):
        yield (f"{code}/Screenshot-{n}.png", 2560, 1440,
               waves(1810, 720, [420, 620, 820, 1020]) +
               f'<div style="position:absolute;inset-inline-start:170px;top:0;bottom:0;width:980px;display:flex;'
               f'flex-direction:column;justify-content:center"><div class="brand"><img src="{logo}">BlueGuard</div>'
               f'<h1>{text(shot["title"])}</h1><p>{text(shot["text"])}</p></div>{picture}', code, rtl)

    def cover(w, cy, radii, logo_top, logo_width, name_top, name_size, tagline_size):
        return (waves(w // 2, cy, radii) +
                f'<img src="{logo}" style="position:absolute;left:{(w - logo_width) // 2}px;top:{logo_top}px;width:{logo_width}px">'
                f'<div style="position:absolute;left:100px;right:100px;top:{name_top}px;text-align:center">'
                f'<div style="font-size:{name_size}px;font-weight:600;letter-spacing:-.02em">BlueGuard</div>'
                f'<p style="font-size:{tagline_size}px;margin-top:20px">{text(listing["tagline"])}</p></div>')
    yield (f"{code}/BoxArt-2160x2160.png", 2160, 2160, cover(2160, 900, [520, 720, 920, 1120], 420, 820, 1500, 190, 72),
           code, rtl, "1300px 1100px at 50% 42%", "1400px 900px at 50% 110%")
    yield (f"{code}/PosterArt-1440x2160.png", 1440, 2160, cover(1440, 860, [420, 580, 740, 900], 470, 660, 1400, 160, 60),
           code, rtl, "1100px 1100px at 50% 40%", "1200px 900px at 50% 110%")


def art(listings, only):
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        jobs = []
        for code in only or listings:
            crops = pathlib.Path(tmp) / code
            crops.mkdir()
            jobs += localized(code, listings[code], crops)
        # The Store lays its title over the lower left, so that area stays quiet and wordless.
        jobs.append(("SuperHeroArt-3840x2160.png", 3840, 2160, waves(2760, 980, [640, 900, 1160, 1420, 1680]) +
                     f'<img src="{LOGO.as_uri()}" style="position:absolute;left:2250px;top:390px;width:1020px">',
                     "en-us", False, "2000px 1500px at 72% 45%", "2200px 1400px at 0% 110%"))
        with ThreadPoolExecutor(max(1, (os.cpu_count() or 4) // 3)) as pool:
            list(pool.map(lambda job: render(pathlib.Path(tmp) / "profiles", *job), jobs))

    # Store logos: the mark alone on transparent, as the app tiles use it, at each tile size.
    icon = Image.open(REPO / "BlueGuard" / "Assets" / "Logo" / "Square44x44Logo.targetsize-256.png").convert("RGBA")
    for size in (300, 150, 71):
        canvas = Image.new("RGBA", (size, size))
        side = round(size * 0.88)
        canvas.alpha_composite(icon.resize((side, side), Image.LANCZOS), ((size - side) // 2, (size - side) // 2))
        canvas.save(OUT / f"Square{size}x{size}Logo.png")


def write_import(listings, exported):
    """Fills the exported CSV with these listings; everything else in it stays as it was."""
    with open(exported, encoding="utf-8-sig", newline="") as f:
        rows = list(csv.reader(f))
    header = rows[0]
    if header[0] != "Field":
        sys.exit(f"{exported} isn't a Partner Center listing export")
    by_field = {row[0]: row for row in rows[1:] if row}
    english = header.index("en-us")
    for code, listing in listings.items():
        if code not in header:
            # A new language starts from English for what isn't managed here, such as copyright.
            header.append(code)
            for row in rows[1:]:
                row.append(row[english])
        column = header.index(code)

        def put(field, value):
            if field not in by_field:
                sys.exit(f"{exported} has no {field} row; has Partner Center's format changed?")
            by_field[field][column] = value

        def put_list(field, values, most):
            for n in range(most):
                put(f"{field}{n + 1}", values[n] if n < len(values) else "")

        put("Description", listing["description"])
        put("ShortDescription", listing["short_description"])
        put_list("Feature", listing["features"], 20)
        put_list("SearchTerm", listing["search_terms"], 7)
        put_list("DesktopScreenshotCaption", [s["caption"] for s in listing["screenshots"]], 4)
        for field, name in [(f, f"{code}/{n}") for f, n in ART.items()] + list(SHARED_ART.items()):
            if not (OUT / name).exists():
                sys.exit(f"{name} hasn't been rendered; run art first")
            put(field, f"{OUT.name}/{name}")  # paths start with the imported folder's own name
    with open(OUT / "listings.csv", "w", encoding="utf-8", newline="") as f:
        csv.writer(f).writerows(rows)
    print(f"wrote {OUT / 'listings.csv'}: {len(listings)} languages. Import the folder {OUT}")


def main(command="", *args):
    listings, app = load()
    problems = check(listings, app)
    if problems:
        sys.exit("\n".join(problems))
    match command:
        case "check":
            print(f"{len(listings)} listings and their app strings are complete")
        case "art":
            unknown = set(args) - listings.keys()
            if unknown:
                sys.exit(f"No listing for {', '.join(sorted(unknown))}")
            art(listings, args)
        case "import" if len(args) == 1:
            write_import(listings, args[0])
        case _:
            sys.exit(__doc__)


if __name__ == "__main__":
    if sys.argv[1:2] == ["art"]:
        from PIL import Image  # only the art needs it
    main(*sys.argv[1:])
