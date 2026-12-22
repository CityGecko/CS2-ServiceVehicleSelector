// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Diagnostics;
using System.IO;
using Colossal.IO.AssetDatabase;
using Colossal.PSI.Environment;
using Game.Modding;
using Game.Settings;
using ServiceVehicleSelector.Systems;
using Unity.Entities;

namespace ServiceVehicleSelector
{
    /// <summary>Options page. The vehicle choice itself is not here: it belongs to the buildings and is saved with the city.</summary>
    [FileLocation(nameof(ServiceVehicleSelector))]
    [SettingsUITabOrder(kSection, kHelpTab, kSupportTab)]
    [SettingsUIGroupOrder(kVersionGroup, kCityGroup, kHelpGroup, kLogGroup)]
    [SettingsUIShowGroupName(kCityGroup)]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kHelpTab = "HelpTab";
        public const string kSupportTab = "SupportTab";
        public const string kVersionGroup = "Version";
        public const string kCityGroup = "City";
        public const string kLogGroup = "Log";
        public const string kHelpGroup = "Help";
        private const string kLogButtons = "LogButtons";
        private const string kLinkButtons = "LinkButtons";

        public Setting(IMod mod)
            : base(mod)
        {
            SetDefaults();
        }

        /// <summary>Warning at the top of the page while Vehicle Controller is active. The text is the label, see Localization.</summary>
        [SettingsUIMultilineText("Media/Misc/Warning.svg")]
        [SettingsUIHideByCondition(typeof(Setting), nameof(NoVehicleController))]
        [SettingsUISection(kSection, kVersionGroup)]
        public string VehicleControllerWarning => string.Empty;

        public bool NoVehicleController() => !VehicleControllerNotice.VehicleControllerActive;

        [SettingsUISection(kSection, kVersionGroup)]
        public string ModVersion => Mod.Version;

        [SettingsUIButton]
        [SettingsUIButtonGroup(kLinkButtons)]
        [SettingsUISection(kSection, kVersionGroup)]
        public bool OpenGitHub
        {
            set { UnityEngine.Application.OpenURL(Mod.GitHubUrl); }
        }

        [SettingsUIButton]
        [SettingsUIButtonGroup(kLinkButtons)]
        [SettingsUIHideByCondition(typeof(Setting), nameof(HasNoParadoxModsPage))]
        [SettingsUISection(kSection, kVersionGroup)]
        public bool OpenParadoxMods
        {
            set { UnityEngine.Application.OpenURL($"https://mods.paradoxplaza.com/mods/{Mod.ParadoxModsId}/Windows"); }
        }

        /// <summary>No button before the mod has a page.</summary>
        public bool HasNoParadoxModsPage() => Mod.ParadoxModsId.Length == 0;

        // ------------------------------------------------------------------ city

        [SettingsUIButton]
        [SettingsUIConfirmation]
        [SettingsUIDisableByCondition(typeof(Setting), nameof(NothingChosen))]
        [SettingsUISection(kSection, kCityGroup)]
        public bool ClearAll
        {
            set { Choice?.ClearAll(); }
        }

        public bool NothingChosen() => Choice?.IsEmpty ?? true;

        private static VehicleChoiceSystem Choice =>
            World.DefaultGameObjectInjectionWorld?.GetExistingSystemManaged<VehicleChoiceSystem>();

        // ------------------------------------------------------------------ log

        /// <summary>Off: only start, saving, loading and errors are logged.</summary>
        [SettingsUISection(kSupportTab, kLogGroup)]
        public bool DetailedLog { get; set; }

        [SettingsUIButton]
        [SettingsUIButtonGroup(kLogButtons)]
        [SettingsUISection(kSupportTab, kLogGroup)]
        public bool OpenModLog
        {
            set { Open(Path.Combine(EnvPath.kUserDataPath, "Logs", nameof(ServiceVehicleSelector) + ".log")); }
        }

        [SettingsUIButton]
        [SettingsUIButtonGroup(kLogButtons)]
        [SettingsUISection(kSupportTab, kLogGroup)]
        public bool OpenGameLog
        {
            set { Open(UnityEngine.Application.consoleLogPath); }
        }

        private static void Open(string file)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = Path.GetFullPath(file), UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Mod.log.Warn(ex, $"Cannot open {file}");
            }
        }

        // ------------------------------------------------------------------ help

        // One paragraph each. The text is the label, see Localization.

        [SettingsUIMultilineText]
        [SettingsUISection(kHelpTab, kHelpGroup)]
        public string Help1 => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHelpTab, kHelpGroup)]
        public string Help2 => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHelpTab, kHelpGroup)]
        public string Help3 => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHelpTab, kHelpGroup)]
        public string Help4 => string.Empty;

        [SettingsUIMultilineText]
        [SettingsUISection(kHelpTab, kHelpGroup)]
        public string Help5 => string.Empty;

        public override void SetDefaults()
        {
            DetailedLog = false;
        }
    }
}
