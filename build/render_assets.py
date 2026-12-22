# Copyright (C) 2026 Niclas Rogulski. All rights reserved.
# SPDX-License-Identifier: MPL-2.0
"""Renders every packaged image in BlueGuard/Assets from the SVG masters in BlueGuard/Assets/Source.

Needs Microsoft Edge (for SVG rendering) and Pillow:  python build/render_assets.py
"""
import os
import pathlib
import subprocess
import tempfile

from PIL import Image

ROOT = pathlib.Path(__file__).resolve().parents[1] / "BlueGuard" / "Assets"
SOURCE = ROOT / "Source"
EDGE = pathlib.Path(os.environ.get("ProgramFiles(x86)", r"C:\Program Files (x86)")) / "Microsoft/Edge/Application/msedge.exe"
MASTER = 2048
SCALES = [100, 125, 150, 200, 400]
TARGET_SIZES = [16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256]
ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]
STATUS = {"Active": "badge_on", "Paused": "badge_paused", "Off": "badge_off", "Alert": "badge_alert"}
OVERLAY = {"Active": "overlay_on", "Paused": "overlay_paused", "Off": "overlay_off", "Alert": "overlay_alert"}


def render(svg: str, tmp: pathlib.Path) -> Image.Image:
    html = tmp / f"{svg}.html"
    png = tmp / f"{svg}.png"
    html.write_text(
        f'<html><body style="margin:0"><img src="{(SOURCE / svg).with_suffix(".svg").as_uri()}" '
        f'style="width:{MASTER}px;height:{MASTER}px;object-fit:contain;display:block"></body></html>',
        encoding="utf-8")
    subprocess.run([str(EDGE), "--headless=new", "--disable-gpu", "--hide-scrollbars",
                    "--default-background-color=00000000", f"--window-size={MASTER},{MASTER}",
                    f"--screenshot={png}", html.as_uri()], check=True, capture_output=True)
    return Image.open(png).convert("RGBA")


def fit(logo: Image.Image, width: int, height: int, fill: float) -> Image.Image:
    """Centres the logo on a transparent canvas, its height a `fill` fraction of the canvas's smaller side."""
    side = round(min(width, height) * fill)
    canvas = Image.new("RGBA", (width, height))
    canvas.alpha_composite(logo.resize((side, side), Image.LANCZOS), ((width - side) // 2, (height - side) // 2))
    return canvas


def save_ico(logo: Image.Image, path: pathlib.Path) -> None:
    frames = [logo.resize((s, s), Image.LANCZOS) for s in ICO_SIZES]
    frames[-1].save(path, format="ICO", sizes=[(s, s) for s in ICO_SIZES], append_images=frames[:-1])


def main() -> None:
    logo_dir, status_dir = ROOT / "Logo", ROOT / "Status"
    logo_dir.mkdir(exist_ok=True)
    status_dir.mkdir(exist_ok=True)

    with tempfile.TemporaryDirectory() as tmp:
        tmp = pathlib.Path(tmp)
        logo = render("badge", tmp)

        # Taskbar, Start and title bar: full-bleed, since Windows pads these itself.
        for size in TARGET_SIZES:
            icon = logo.resize((size, size), Image.LANCZOS)
            icon.save(logo_dir / f"Square44x44Logo.targetsize-{size}.png")
            icon.save(logo_dir / f"Square44x44Logo.targetsize-{size}_altform-unplated.png")
            icon.save(logo_dir / f"Square44x44Logo.targetsize-{size}_altform-lightunplated.png")

        # Tiles, Store logo and splash, at every scale. Fill follows the Windows tile padding guidance.
        tiles = {"Square44x44Logo": (44, 44, 1.0), "Square71x71Logo": (71, 71, 0.7),
                 "Square150x150Logo": (150, 150, 0.6), "Wide310x150Logo": (310, 150, 0.6),
                 "StoreLogo": (50, 50, 1.0), "SplashScreen": (620, 300, 0.5)}
        for name, (w, h, fill) in tiles.items():
            for scale in SCALES:
                fit(logo, round(w * scale / 100), round(h * scale / 100), fill).save(
                    logo_dir / f"{name}.scale-{scale}.png")

        save_ico(logo, logo_dir / "AppIcon.ico")

        for name, svg in STATUS.items():
            badge = render(svg, tmp)
            save_ico(badge, status_dir / f"{name}.ico")
            badge.resize((256, 256), Image.LANCZOS).save(status_dir / f"{name}.png")

        # Taskbar overlays are drawn small (16px at 100%), so only small frames are needed.
        for name, svg in OVERLAY.items():
            frames = [render(svg, tmp).resize((s, s), Image.LANCZOS) for s in (16, 20, 24, 32, 48)]
            frames[-1].save(status_dir / f"{name}Overlay.ico", format="ICO",
                            sizes=[f.size for f in frames], append_images=frames[:-1])
            # The same badge on the radio rows of the settings window.
            render(svg, tmp).resize((64, 64), Image.LANCZOS).save(status_dir / f"{name}Overlay.png")


if __name__ == "__main__":
    main()
