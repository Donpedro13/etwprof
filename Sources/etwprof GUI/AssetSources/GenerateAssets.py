"""Generates the raster images in ../Assets from etwprof-dark.svg and etwprof-light.svg.

Usage: python GenerateAssets.py (dependencies: pip install -r requirements.txt)

The generated images are committed, so run this script after modifying the SVGs, and commit the results.

The dark variant is the default (used where the theme can't be followed, e.g. the icon of the executable), the light
variant is used for light themes: by the app for its own logos, and by the shell for the taskbar icon of the package.
"""

import io
from pathlib import Path

import resvg_py
from PIL import Image

SOURCE_DIR = Path(__file__).resolve().parent
ASSETS_DIR = SOURCE_DIR.parent / "Assets"
SVG_PATHS = {
    "dark": SOURCE_DIR / "logo-dark.svg",
    "light": SOURCE_DIR / "logo-light.svg",
}

# Square images: file name -> (variant, edge length in pixels)
SQUARE_IMAGES = {
    "Logo256.png": ("dark", 256),  # About page
    "Logo256Light.png": ("light", 256),
    "Square150x150Logo.png": ("dark", 150),
    "Square44x44Logo.png": ("dark", 44),  # Also the title bar icon
    "Square44x44LogoLight.png": ("light", 44),
    # Taskbar icon of the package; "lightunplated" is used when the taskbar is light
    "Square44x44Logo.targetsize-24_altform-unplated.png": ("dark", 24),
    "Square44x44Logo.targetsize-24_altform-lightunplated.png": ("light", 24),
    "StoreLogo.png": ("dark", 50),
}

# Wide images: file name -> (variant, canvas size, logo edge length); the logo is centered on a transparent canvas
WIDE_IMAGES = {
    "Wide310x150Logo.png": ("dark", (310, 150), 150),
}

# Icons: file name -> variant; logo.ico is also the icon of the executable
ICONS = {
    "logo.ico": "dark",
    "logoLight.ico": "light",
}
ICON_SIZES = [16, 24, 32, 48, 256]


def render(variant: str, size: int) -> Image.Image:
    # Each size is rendered from the vector source (as opposed to downscaling a large image) for sharper results
    png = resvg_py.svg_to_bytes(svg_path=str(SVG_PATHS[variant]), width=size, height=size)
    return Image.open(io.BytesIO(bytes(png))).convert("RGBA")


def main() -> None:
    for name, (variant, size) in SQUARE_IMAGES.items():
        render(variant, size).save(ASSETS_DIR / name, optimize=True)

    for name, (variant, (width, height), logo_size) in WIDE_IMAGES.items():
        canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
        canvas.alpha_composite(render(variant, logo_size), ((width - logo_size) // 2, (height - logo_size) // 2))
        canvas.save(ASSETS_DIR / name, optimize=True)

    for name, variant in ICONS.items():
        frames = [render(variant, size) for size in ICON_SIZES]
        frames[-1].save(ASSETS_DIR / name, sizes=[(s, s) for s in ICON_SIZES], append_images=frames[:-1])

    print(f"Generated images in {ASSETS_DIR}")


if __name__ == "__main__":
    main()
