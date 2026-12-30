#!/usr/bin/env python3
"""Makes the website's pictures of the app (site/assets/{mac,windows}-{overview,overview-light,gaming,optimize}.webp,
{mac,windows}-backdrop-{aurora,dunes}.webp: the Overview over two of the background pictures, since 1.8.2, and the
"New in 1.8.4" pictures: windows-boosts.webp, the Gaming page scrolled to its boosts, and mac-speedtest.webp, the
Storage page scrolled to the drive speed test; and since 1.8.6 windows-drivers.webp and windows-applications.webp, the two
new Windows pages, and mac-memory.webp, the Memory page with its lit ring card over the frosted glass; and since 1.9.2
{mac,windows}-sidebar.webp, the Memory page over the Bloom picture with the liquid glass sidebar; and since 1.9.3
mac-appearance.webp, Settings › Appearance scrolled to the sidebar's look and the gradient noise; and since 1.9.4
mac-boosts.webp, the Gaming page scrolled to its performance boosts; and since 1.9.5 windows-overlay.webp, the overlay's
settings open with Real FPS and Input latency in its preview (over the Gaming page since 1.9.6); and since 1.9.9
{mac,windows}-versions.webp, Settings › Updates scrolled to Other versions with 1.9.6 chosen, and windows-processor.webp,
the Processor page with its health card speaking of a liquid cooler; and since 2.0.0 windows-tuning.webp, the Gaming page
scrolled to Overclocking & Undervolting (1.9.6–1.9.8 had one too; since 2.0.2 with all four presets found, in a
1709 × 1166 window); and since 2.0.1 windows-overlay-views.webp, the overlay's Expanded
and Compact views over a drawn landscape.)

From the 2× window pictures of the sample machines (1440 × 960 points, so 2880 × 1920 pixels):
  Mac:     tools/Coreloom.MacShots (overview.png, overview-light.png, gaming.png, optimize.png, storage-speedtest.png,
           memory.png, settings-appearance-sidebar.png, gaming-boosts.png, settings-versions.png from a run with --versions
           --only=settings, and sidebar-liquid.png: memory.png from a run with
           --backdrop=image:bloom --opacity=100 --blur=0 --sidebar=liquidglass); run with
           --wallpaper=<picture> for the MacBook's desktop picture, and once more with --backdrop=image:aurora and
           --backdrop=image:dunes, its overview.png copied into the folder as backdrop-aurora.png and backdrop-dunes.png. Headless pictures have no window buttons, so the
           close, minimize and zoom buttons are drawn where the app puts them: inside the sidebar's glass, 16 points in,
           centred 20 points below its top.
  Windows: tools/Coreloom.PageShots on Windows (windows-overview.png, windows-overview-light.png, windows-gaming.png,
           windows-optimize.png, windows-overview-aurora.png, windows-overview-dunes.png, windows-gaming-boosts.png,
           windows-drivers.png, windows-applications.png, windows-sidebar-liquid.png, windows-overlay-settings.png,
           windows-versions.png, windows-processor.png, windows-tuning-found.png and windows-overlay-views.png on the pageshots-output branch).

    python3 build/site/make-site-shots.py <MacShots folder> <PageShots folder>
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "site" / "assets"
WIDTH = 1600
SCALE = 2           # pixels per point in the pictures
GLASS = (10, 10)     # the sidebar's top-left, points
LIGHTS = [("#FF5F57", "#E0443E"), ("#FEBC2E", "#DEA123"), ("#28C840", "#1AAB29")]


def window_buttons(image):
    """Draws the close, minimize and zoom buttons where the Mac app places them."""
    big = image.convert("RGBA").resize((image.width * 2, image.height * 2), Image.LANCZOS)
    d = ImageDraw.Draw(big)
    k = SCALE * 2
    left, centre = GLASS[0] + 16, GLASS[1] + 20
    for i, (fill, edge) in enumerate(LIGHTS):
        cx = (left + 7 + i * 20) * k
        r = 6 * k
        d.ellipse((cx - r, centre * k - r, cx + r, centre * k + r), fill=fill, outline=edge, width=max(1, k // 2))
    return big.resize(image.size, Image.LANCZOS)


def save(image, name):
    height = round(image.height * WIDTH / image.width)
    image = image.convert("RGB").resize((WIDTH, height), Image.LANCZOS)
    target = OUT / f"{name}.webp"
    image.save(target, "WEBP", quality=88, method=6)
    print(target.relative_to(ROOT), image.size, f"{target.stat().st_size // 1024} KB")


def main():
    mac, windows = Path(sys.argv[1]), Path(sys.argv[2])
    for source, name in [("overview", "mac-overview"), ("overview-light", "mac-overview-light"), ("gaming", "mac-gaming"), ("optimize", "mac-optimize"),
                         ("backdrop-aurora", "mac-backdrop-aurora"), ("backdrop-dunes", "mac-backdrop-dunes"),
                         ("storage-speedtest", "mac-speedtest"), ("memory", "mac-memory"),
                         ("sidebar-liquid", "mac-sidebar"), ("settings-appearance-sidebar", "mac-appearance"),
                         ("gaming-boosts", "mac-boosts"), ("settings-versions", "mac-versions")]:
        path = mac / f"{source}.png"
        if path.exists():
            save(window_buttons(Image.open(path)), name)
    for source, name in [("windows-overview", "windows-overview"), ("windows-overview-light", "windows-overview-light"),
                         ("windows-gaming", "windows-gaming"), ("windows-optimize", "windows-optimize"),
                         ("windows-overview-aurora", "windows-backdrop-aurora"), ("windows-overview-dunes", "windows-backdrop-dunes"),
                         ("windows-gaming-boosts", "windows-boosts"), ("windows-drivers", "windows-drivers"),
                         ("windows-applications", "windows-applications"), ("windows-sidebar-liquid", "windows-sidebar"),
                         ("windows-overlay-settings", "windows-overlay"), ("windows-versions", "windows-versions"),
                         ("windows-processor", "windows-processor"), ("windows-tuning-found", "windows-tuning"),
                         ("windows-overlay-views", "windows-overlay-views")]:
        path = windows / f"{source}.png"
        if path.exists():
            save(Image.open(path), name)


if __name__ == "__main__":
    main()
