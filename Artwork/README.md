# Artwork

Preview image for Paradox Mods: `ServiceVehicleSelector/Properties/Thumbnail.png` (1:1), a copy of `svs-evo-preview.png`.

Drawn with Microsoft Copilot (`SVS.png`), then edited:

    python -I neutralize-logo.py SVS.png svs-evo-preview.png

Small marks on the truck and the police car that look like those of real brands are removed.

`svs-evo-wide.png` is the first version in 3:2, for example for GitHub.

`Screenshots/` holds the pictures for Paradox Mods (1920x1200): game screenshots with text added in Paint.net; the city name, the company name and the account are covered.

`make-wide.py` (from AVO evo) makes `Screenshots/00-preview.jpg`, the first picture on Paradox Mods: the square preview at 1200x1200 in the middle of 1920x1200, the sides continued with the colour of its edge.

    python -I make-wide.py ../ServiceVehicleSelector/Properties/Thumbnail.png Screenshots/00-preview.jpg
