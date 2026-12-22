"""Removes the small brand marks on the vehicles: python -I neutralize-logo.py SVS.png svs-evo-preview.png"""
import sys
import numpy as np
from PIL import Image

a = np.asarray(Image.open(sys.argv[1]).convert("RGB")).astype(float).copy()


def across(x0, x1, y0, y1):
    """Refills each row from its left to its right neighbour."""
    for y in range(y0, y1 + 1):
        t = np.linspace(0, 1, x1 - x0 + 3)[1:-1, None]
        a[y, x0:x1 + 1] = a[y, x0 - 1] * (1 - t) + a[y, x1 + 1] * t


def down(x0, x1, y0, y1):
    """Refills each column from the row above to the row below."""
    for x in range(x0, x1 + 1):
        t = np.linspace(0, 1, y1 - y0 + 3)[1:-1, None]
        a[y0:y1 + 1, x] = a[y0 - 1, x] * (1 - t) + a[y1 + 1, x] * t


across(808, 816, 709, 716)  # truck: figure on the bonnet
across(804, 822, 715, 724)  # truck: red oval
down(348, 361, 758, 767)    # police car: emblem on the grille
Image.fromarray(a.round().clip(0, 255).astype("uint8")).save(sys.argv[2], optimize=True)
