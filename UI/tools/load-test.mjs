// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

// Loads the built UI module outside the game and registers it. Every game part the module asks for is checked
// against the game's own index.js, and the tab functions are run once.
// Usage: node tools/load-test.mjs <ServiceVehicleSelector.mjs> <Cities2_Data/Content/Game/UI/index.js>
import { readFileSync } from "fs";
import { pathToFileURL } from "url";
import { resolve } from "path";

const game = readFileSync(process.argv[3], "utf8");
const check = (path, name) => {
    const start = game.indexOf(`.add("${path}"`);
    if (start < 0) throw new Error(`the game has no module ${path}`);
    const end = game.indexOf("}});", start);
    if (!game.slice(start, end).includes(`get ${name}()`)) throw new Error(`${path} does not export ${name}`);
};
const anything = () => new Proxy(function () {}, { get: (_, key) => (key === Symbol.toPrimitive ? () => "" : anything()), apply: () => anything() });
globalThis.window = globalThis;
globalThis.document ??= { currentScript: null, getElementsByTagName: () => [] };
for (const name of ["cs2/api", "cs2/l10n", "cs2/ui", "React", "ReactDOM"]) globalThis[name] = anything();
globalThis["cs2/modding"] = { getModule: (path, name) => (check(path, name), anything()) };

const parts = {};
const module = await import(pathToFileURL(resolve(process.argv[2])).href);
module.default({ extend: (path, name, change) => (check(path, name), (parts[name] = change)), append: () => {} });

const tabs = parts.SELECTED_INFO_PANEL_TABS([{ id: 0 }, { id: 1 }, { id: 2 }]);
const section = Object.keys(parts.selectedInfoSectionComponents({}))[0];
const getTab = parts.getSectionTab(() => 0);
if (tabs.length !== 4 || tabs[2].sections[0] !== section || getTab(section) !== tabs[2].id || getTab("other") !== 0) {
    throw new Error("the tab is not connected to its section");
}
console.log("LOAD_OK", Object.keys(parts).join(", "), "| section", section);
