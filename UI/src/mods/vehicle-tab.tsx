// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

import { trigger } from "cs2/api";
import { useLocalization } from "cs2/l10n";
import { getModule } from "cs2/modding";
import { Button, Tooltip } from "cs2/ui";
import tabIcon from "images/svs-tab.png";
import styles from "./vehicle-tab.module.scss";

/** Tab of the game, with its look and sound. */
const Tab: any = getModule("game-ui/common/tabs/tabs.tsx", "Tab");

/** Data written by VehicleChoiceSection.OnWriteProperties (C#). */
interface Vehicle {
    prefab: string;
    /** Own icon of the vehicle, empty if it has none. */
    icon: string;
    chosen: boolean;
    /** Delivery trucks: the biggest load, 0 for all others. */
    capacity: number;
    /** Flags of the theme (European, North American). */
    icons: string[];
}

interface Kind {
    id: string;
    vehicles: Vehicle[];
}

/** Other buildings of the same type. */
interface Same {
    total: number;
    /** Of these, how many have another choice. */
    different: number;
}

/** Deliveries of one good since the last change of the choice that went with the game's truck. */
interface Misfit {
    /** Name of the good, rarely several separated by ", ". */
    goods: string;
    count: number;
    /** The biggest load and what the ticked trucks take of this good (0: they may not carry it). */
    load: number;
    room: number;
}

interface SectionProps {
    misfits: Misfit[];
    avo: boolean;
    canPaste: boolean;
    /** A company (shop, factory, warehouse): its area and what it makes, sells or stores. "Same" then means this type. Empty: no company. */
    area: string;
    product: string;
    /** What a factory uses, only if several types of factories make the same product. */
    madeOf: string;
    city: Same;
    district: Same;
    kinds: Kind[];
}

const TAB_ID = "ServiceVehicleSelector";
const SECTION_TYPE = "ServiceVehicleSelector.Systems.VehicleChoiceSection";

// The same parts as in the game's vehicle choice of transport lines, so both look and work alike.
const PANEL = "game-ui/game/components/selected-info-panel/";
const SHARED = PANEL + "shared-components/";
const LINE_CHOICE = PANEL + "selected-info-sections/route-sections/select-vehicles-section/";
const DROPDOWN = "game-ui/common/input/dropdown/";
const InfoSection: any = getModule(SHARED + "info-section/info-section.tsx", "InfoSection");
const InfoRow: any = getModule(SHARED + "info-row/info-row.tsx", "InfoRow");
const InfoWrapBox: any = getModule(SHARED + "info-section/info-wrap-box.tsx", "InfoWrapBox");
const Dropdown: any = getModule(DROPDOWN + "dropdown.tsx", "Dropdown");
const DropdownToggle: any = getModule(DROPDOWN + "dropdown-toggle.tsx", "DropdownToggle");
const DropdownFlagItem: any = getModule(DROPDOWN + "items/dropdown-flag-item.tsx", "DropdownFlagItem");
const LocalizedNumber: any = getModule("game-ui/common/localization/localized-number.tsx", "LocalizedNumber");
const dropdownTheme: any = getModule("game-ui/game/themes/game-dropdown.module.scss", "classes");
const itemTheme: any = getModule(LINE_CHOICE + "select-vehicles-dropdown-item.module.scss", "classes");
const line: any = getModule(LINE_CHOICE + "select-vehicles-section.module.scss", "classes");

/** Icons for vehicles without their own: the same as the category icons of AVO evo (CATEGORY_ICONS), please keep in step. */
const KIND_ICONS: Record<string, string> = {
    PoliceCar: "Police",
    PoliceHelicopter: "Police",
    FireEngine: "FireSafety",
    FireHelicopter: "FireSafety",
    Ambulance: "Healthcare",
    MedicalHelicopter: "Healthcare",
    Hearse: "Deathcare",
    GarbageTruck: "Garbage",
    PostVan: "PostService",
    Maintenance: "RoadMaintenanceDepot",
    PrisonVan: "Police",
    EvacuationBus: "Bus",
    Taxi: "Taxi",
    DeliveryTruck: "CargoTruck",
};

/** Names of the company areas, texts of the game. */
const AREAS: Record<string, string> = {
    Commercial: "EconomyPanel.TAX_AREA_TITLE[Commercial]",
    Industrial: "EconomyPanel.TAX_AREA_TITLE[Industrial]",
    Office: "EconomyPanel.TAX_AREA_TITLE[Office]",
    Extractor: "SelectedInfoPanel.INDUSTRIAL_TYPE[Extractor]",
    Storage: "SelectedInfoPanel.INDUSTRIAL_TYPE[Storage]",
};

const vehicleIcon = (vehicle: Vehicle, kind: string) =>
    vehicle.icon || `Media/Game/Icons/${KIND_ICONS[kind] ?? "Transportation"}.svg`;

/** A text with line breaks as its own lines; an empty line keeps its height (tooltips show one paragraph otherwise). */
const Lines = ({ text }: { text: string }) => (
    <>
        {text.split("\n").map((line, i) => (
            <div key={i}>{line === "" ? "\u00a0" : line}</div>
        ))}
    </>
);

const useTexts = () => {
    const loc = useLocalization();
    const { translate } = loc;
    return {
        t: (key: string, fallback: string) => translate(`ServiceVehicleSelector.UI[${key}]`, fallback) ?? fallback,
        // Like the cargo capacity elsewhere in the game, in the units the player has set.
        weight: (value: number): string => LocalizedNumber.renderString(loc, { value, unit: "weight" }),
        goodsName: (goods: string) => goods.split(", ").map((g) => translate(`Resources.TITLE[${g}]`, g) ?? g).join(" / "),
        areaName: (area: string) => translate(AREAS[area] ?? area, area) ?? area,
        vehicleName: (prefab: string) => translate(`Assets.NAME[${prefab}]`, prefab) ?? prefab,
    };
};

const toggle = (prefab: string) => trigger("svs", "toggle", prefab);
const openAvo = (prefab: string) => trigger("avo", "openWith", prefab);

const VehicleLabel = ({ vehicle, kind }: { vehicle: Vehicle; kind: string }) => {
    const { vehicleName, weight } = useTexts();
    return (
        <>
            <img src={vehicleIcon(vehicle, kind)} className={line.thumb} />
            {vehicle.icons.map((icon, i) => (
                <img key={i} src={icon} className={line.thumb} />
            ))}
            <div className={line.label}>
                {vehicleName(vehicle.prefab) + (vehicle.capacity > 0 ? ` (${weight(vehicle.capacity)})` : "")}
            </div>
        </>
    );
};

/** Tells why the game's truck went although others are ticked. Nothing is lost or blocked, so it is no warning. */
const MisfitNote = ({ misfits }: { misfits: Misfit[] }) => {
    const { t, weight, goodsName } = useTexts();
    if (misfits.length === 0) return null;
    const reason = (m: Misfit) =>
        (m.room > 0
            ? t("TOO_BIG", "The load was too big ({LOAD}), the ticked trucks take {ROOM} at most.")
            : t("WRONG_GOODS", "The ticked trucks may not carry these goods.")
        )
            .replace("{LOAD}", weight(m.load))
            .replace("{ROOM}", weight(m.room));
    return (
        <div className={styles.note}>
            <img src="Media/Game/Icons/AdvisorInfoViewWhite.svg" className={styles.noteIcon} />
            <div className={styles.noteText}>
                <div className={styles.noteTitle}>{t("MISFIT", "The game sent its own trucks")}</div>
                {misfits.map((m) => (
                    <div key={m.goods} className={styles.noteLine}>{`${goodsName(m.goods)} (${m.count}×): ${reason(m)}`}</div>
                ))}
                <div className={styles.noteLine}>{t("MISFIT_HINT", "Also tick a suitable truck to choose for these deliveries too.")}</div>
            </div>
        </div>
    );
};

const KindChoice = ({ kind, avo, misfits }: { kind: Kind; avo: boolean; misfits: Misfit[] }) => {
    const { t } = useTexts();
    const chosen = kind.vehicles.filter((v) => v.chosen);
    const items = kind.vehicles.map((vehicle) => (
        <DropdownFlagItem
            key={vehicle.prefab}
            theme={itemTheme}
            value={vehicle.prefab}
            focusKey={vehicle.prefab}
            checked={vehicle.chosen}
            onChange={toggle}
        >
            <div className={line.item}>
                <VehicleLabel vehicle={vehicle} kind={kind.id} />
            </div>
        </DropdownFlagItem>
    ));
    return (
        <InfoSection disableFocus={true} tooltip={
            <Lines text={
                kind.id === "DeliveryTruck"
                    ? t("HINT_TRUCK", "Only trucks for the goods of this building. If the load does not fit, the game's truck goes.")
                    : t("HINT", "Tick one or more vehicles. Nothing ticked: the game chooses.")
            } />
        }>
            <InfoRow
                left={t(`KIND_${kind.id}`, kind.id)}
                right={chosen.length === 0 ? t("AUTOMATIC", "The game chooses") : `${chosen.length} / ${kind.vehicles.length}`}
                uppercase={true}
                disableFocus={true}
            />
            <InfoRow
                disableFocus={true}
                left={
                    <Dropdown theme={dropdownTheme} content={items}>
                        <DropdownToggle showHint={true} sounds={null} className={line.dropdown}>
                            <div className={line.dropdownLabel}>{t("SELECT", "Select vehicles")}</div>
                        </DropdownToggle>
                    </Dropdown>
                }
            />
            {chosen.length > 0 && (
                <InfoWrapBox className={line.wrapbox}>
                    {chosen.map((vehicle) => (
                        <div key={vehicle.prefab} className={`${line.item} ${line.pill}`}>
                            <VehicleLabel vehicle={vehicle} kind={kind.id} />
                        </div>
                    ))}
                </InfoWrapBox>
            )}
            {kind.id === "DeliveryTruck" && <MisfitNote misfits={misfits} />}
            {avo && (
                <InfoRow
                    disableFocus={true}
                    subRow={true}
                    left="Advanced Vehicle Options"
                    right={
                        <Tooltip tooltip={t("AVO_HINT", "Opens AVO evo with the first ticked vehicle.")}>
                            <Button
                                variant="flat"
                                className={styles.button}
                                onSelect={() => openAvo((chosen[0] ?? kind.vehicles[0]).prefab)}
                            >
                                {t("AVO_OPEN", "Show in AVO")}
                            </Button>
                        </Tooltip>
                    }
                />
            )}
        </InfoSection>
    );
};

const TextButton = ({ text, tooltip, disabled, onSelect }: { text: string; tooltip: string; disabled?: boolean; onSelect: () => void }) => (
    <Tooltip tooltip={tooltip}>
        <Button variant="flat" className={`${styles.button} ${disabled ? styles.disabled : ""}`} disabled={disabled} onSelect={onSelect}>
            {text}
        </Button>
    </Tooltip>
);

/** One line "the same buildings in ...": the button says how many will change and is off when all are alike. */
const ApplyRow = ({ label, same, action }: { label: string; same: Same; action: string }) => {
    const { t } = useTexts();
    if (same.total === 0) return null;
    return (
        <InfoRow
            disableFocus={true}
            subRow={true}
            left={label}
            right={
                <TextButton
                    text={
                        same.different === 0
                            ? t("APPLY_DONE", "All alike")
                            : t("APPLY", "Apply to {0}").replace("{0}", String(same.different))
                    }
                    tooltip={t("APPLY_HINT", "Replaces the choice of all other buildings of exactly this type.")}
                    disabled={same.different === 0}
                    onSelect={() => trigger("svs", action)}
                />
            }
        />
    );
};

const TransferSection = ({ canPaste, area, product, madeOf, city, district }: SectionProps) => {
    const { t, areaName, goodsName } = useTexts();
    return (
        <InfoSection disableFocus={true}>
            <InfoRow
                disableFocus={true}
                uppercase={true}
                left={t("TRANSFER", "Vehicle choice")}
                right={
                    <div className={styles.buttons}>
                        <TextButton
                            text={t("COPY", "Copy")}
                            tooltip={t("COPY_HINT", "Copies the ticked vehicles of this building.")}
                            onSelect={() => trigger("svs", "copy")}
                        />
                        <TextButton
                            text={t("PASTE", "Paste")}
                            tooltip={t("PASTE_HINT", "Uses the copied vehicles here, as far as they suit this building.")}
                            disabled={!canPaste}
                            onSelect={() => trigger("svs", "paste")}
                        />
                    </div>
                }
            />
            {area && city.total > 0 && (
                <InfoRow
                    disableFocus={true}
                    subRow={true}
                    left={t("SAME_TYPE", "Same type")}
                    right={areaName(area) + (product ? `, ${goodsName(product)}` : "") + (madeOf ? ` (${goodsName(madeOf)})` : "")}
                />
            )}
            <ApplyRow label={area ? t("IN_CITY", "In the city") : t("SAME_CITY", "Same buildings in the city")} same={city} action="applyCity" />
            <ApplyRow
                label={area ? t("IN_DISTRICT", "In the district") : t("SAME_DISTRICT", "Same buildings in the district")}
                same={district}
                action="applyDistrict"
            />
        </InfoSection>
    );
};

const VehicleTab = (props: SectionProps) => (
    <>
        {props.kinds.map((kind) => (
            <KindChoice key={kind.id} kind={kind} avo={props.avo} misfits={props.misfits} />
        ))}
        <TransferSection {...props} />
    </>
);

const TabTooltip = () => <>{useTexts().t("TAB", "Vehicle selection")}</>;

/** Content of the tab (key = C# type name of the section). */
export const addSection = (components: any) => {
    components[SECTION_TYPE] = (props: SectionProps) => <VehicleTab {...props} />;
    return components;
};

/** Own tab right after the palette. The game shows it only if the building has the section. */
/**
 * Always in the city, invisible: the game loads a picture only when it is first shown, so the tab icon stayed empty for
 * a moment when the info panel opened. Not display:none, the game may then skip loading it.
 */
export const PreloadTabIcon = () => (
    <img src={tabIcon} style={{ position: "absolute", width: "1rem", height: "1rem", opacity: 0, pointerEvents: "none" }} />
);

export const addTab = (tabs: any[]) => {
    const tab = {
        id: TAB_ID,
        icon: tabIcon,
        tooltip: <TabTooltip />,
        sections: [SECTION_TYPE],
        isVisible: (state: any) => state.hasSections,
    };
    return [...tabs.slice(0, 2), tab, ...tabs.slice(2)];
};

/** The game uses tab icons only as a mask in one colour, so the own tab draws its icon as a picture. Other tabs stay as they are. */
export const extendTabButton = (Original: any) => (props: any) => {
    const { tab, selectedTab, onSelect } = props;
    if (tab.id !== TAB_ID) return <Original {...props} />;
    return (
        <Tooltip tooltip={tab.tooltip}>
            <Tab id={tab.id} selectedId={selectedTab} onSelect={onSelect}>
                <img src={tab.icon} className={selectedTab === tab.id ? styles.tabIcon : styles.tabIconInactive} />
            </Tab>
        </Tooltip>
    );
};

/** The game assigns sections to tabs once when it loads, so the own section is answered here. */
export const extendGetSectionTab = (original: (type: string) => any) => (type: string) =>
    type === SECTION_TYPE ? TAB_ID : original(type);
