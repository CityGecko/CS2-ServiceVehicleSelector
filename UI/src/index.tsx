// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

import { ModRegistrar } from "cs2/modding";
import { addSection, addTab, extendGetSectionTab, extendTabButton, PreloadTabIcon } from "mods/vehicle-tab";
import { VehicleControllerNotice } from "mods/vc-notice";

const PANEL = "game-ui/game/components/selected-info-panel/";
const TABS = PANEL + "selected-info-panel-tabs.tsx";

const register: ModRegistrar = (moduleRegistry) => {
    // The registry hands over any exported value, not only components (the types know only components).
    const registry = moduleRegistry as any;
    registry.extend(TABS, "SELECTED_INFO_PANEL_TABS", addTab);
    registry.extend(TABS, "getSectionTab", extendGetSectionTab);
    registry.extend(TABS, "SelectedInfoPanelTabButton", extendTabButton);
    registry.extend(PANEL + "selected-info-sections/selected-info-sections.tsx", "selectedInfoSectionComponents", addSection);
    // Compatibility warning (Vehicle Controller): in the main menu and in the city.
    moduleRegistry.append("Menu", VehicleControllerNotice);
    moduleRegistry.append("Game", VehicleControllerNotice);
    // Loads the tab icon before the first info panel opens.
    moduleRegistry.append("Game", PreloadTabIcon);
};

export default register;
