## Note on AI assistance
Parts of this mod were developed with the help of AI (Claude by Anthropic). All changes are reviewed and tested in the game by the author before a release.
The preview image and the icon of the tab were drawn with Microsoft Copilot and adjusted with the help of Claude.

# Service Vehicle Selector evo (Cities: Skylines II)

Choose which vehicles a service building or company sends out.

Download: [Paradox Mods](https://mods.paradoxplaza.com/mods/173479/Windows) · Support: [Paradox Forum](https://forum.paradoxplaza.com/forum/threads/service-vehicle-selector-evo-support.1956396/)

## In honour of BloodyPenguin
This mod carries its name in honour of **BloodyPenguin**, a veteran of Cities: Skylines modding, and their
[Service Vehicle Selector](https://github.com/bloodypenguin/Skylines-ServiceVehicleSelector) for the first game.
Thank you for the idea and for years of great mods!

Service Vehicle Selector evo is written from scratch for Cities: Skylines II and contains no code of the original.
It is not made or endorsed by BloodyPenguin.

## How it works
1. Click a service building or a company. The info panel has a new tab with a car.
2. Open the list and tick one or more vehicles - it looks and works like the vehicle choice of transport lines.
3. That's it. The choice belongs to this one building and is saved with your city.
4. Optional: copy the choice and paste it in another building, or apply it to all buildings of exactly the same type in
   the city or the district.

Good to know:
- **Nothing ticked:** the game chooses at random, as usual.
- **Several ticked:** parked vehicles are mixed evenly, each new vehicle is a random one of them.
- **Parked vehicles** change right away. Vehicles on the road finish their job first.
- **A service never stops:** if none of your vehicles can do a job (for example clear snow), the game sends its own.
- The list shows what the game itself could use for this building, plus the vehicles of the other theme
  (European / North American). Vehicles that are still locked are missing.
- The choice grows with every new vehicle in the game. For some services there are only a few so far.
- The number of vehicles stays the same, it belongs to the building.
- Custom vehicles are included. If one is missing later, the mod skips it and uses it again when it is back.

Covered: police, fire and rescue, healthcare, deathcare, garbage, post vans, road and park maintenance, prisons,
emergency shelters, taxi depots and delivery trucks. Buses, trams, trains, ships and planes are not: the game has its own choice for
each line. Machines that work on site (tractors, harvesters, excavators, forklifts) are not covered either.

## Delivery trucks
Shops, factories, warehouses, cargo stations, garbage and post facilities have a list of delivery trucks.
Residential buildings have none, also not those with a shop on the ground floor.

- The list only shows trucks that can carry goods of this building. With the vehicles of the game alone it is often short.
- A tractor unit stands for the whole semi-trailer, the trailer follows from the goods.
- No goods get lost: a truck is only exchanged if a ticked one may carry the goods and the **whole load fits**. Otherwise
  the game's truck goes. So ticking only the van does not turn big deliveries into small ones.
- The list shows how much each truck takes. If deliveries went with the game's truck because the load was too big or the
  goods did not suit, the tab tells which goods and why. Also tick a bigger or another truck to choose for these too.
- For smaller deliveries use No Big Truck evo: it splits them before a truck is sent, where its rules apply.
- The choice can be applied to all companies of the same type. The tab tells which one, for example *Industrial, Textiles*.
- With No Big Truck evo active, a small truck never becomes a semi-trailer.

## Advanced Vehicle Options evo
If AVO evo is active, the tab has a button that opens AVO with the first ticked vehicle. AVO is not required.
Vehicles with spawning switched off in AVO are not in the list.

## Options
The options page shows the mod version with a link to GitHub, and a short help in the tab *How it works*.

- *Clear all choices* removes the vehicle choice of all buildings in the loaded city, after a confirmation.
- Tab *Support*: *Detailed log* writes every change and the exchanged vehicles to `Logs/ServiceVehicleSelector.log`. Off by default.
- Tab *Support*: two buttons open the log of the mod and the log of the game.

## Languages
23 languages. English and German are checked by the author, the others are machine translated. Corrections are welcome.
More can be added as a file in `Translations`, the English text is in `en-EN.csv`.

## Removing the mod
The city loads without it and the game chooses all vehicles again.

## Status
1.0.0, see [CHANGELOG.md](CHANGELOG.md).

## Build
Requires the Cities: Skylines II modding toolchain (installed from the game's options) and once `npm install` in `UI`.

    .\build.ps1

Close the game first: while it is running, the script only compiles the C# code and deploys nothing.

`UI/tools/load-test.mjs` checks the built UI module against the game's own files, e.g. after a game update.

## Translations
Texts are in `ServiceVehicleSelector/Translations` (English source `en-EN.csv`, one file per language).

## License
GNU General Public License v3 or later, see LICENSE.
