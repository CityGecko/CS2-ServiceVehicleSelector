// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Game;
using Game.Modding;
using Game.SceneFlow;

namespace ServiceVehicleSelector
{
    /// <summary>Named in honour of Service Vehicle Selector for Cities: Skylines by BloodyPenguin.</summary>
    public class Mod : IMod
    {
        public const string ModName = "Service Vehicle Selector evo";

        public const string GitHubUrl = "https://github.com/CityGecko/CS2-ServiceVehicleSelector";

        /// <summary>Number of the mod's page on Paradox Mods (also ModId in PublishConfiguration.xml). Empty until the first release.</summary>
        public static readonly string ParadoxModsId = string.Empty;

        /// <summary>Like 1.0.0, set in the project file.</summary>
        public static string Version => typeof(Mod).Assembly.GetName().Version.ToString(3);

        public static ILog log = LogManager.GetLogger(nameof(ServiceVehicleSelector)).SetShowsErrorsInUI(false);

        public static Setting Settings { get; private set; }

        /// <summary>Log line for testing and support, only with the option "Detailed log".</summary>
        public static void Detail(string text)
        {
            if (Settings?.DetailedLog == true)
            {
                log.Info(text);
            }
        }

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info($"{ModName} {Version} loading");

            Settings = new Setting(this);
            Settings.RegisterInOptionsUI();

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
            {
                log.Info($"Mod asset at {asset.path}");
                Localization.Register(System.IO.Path.GetDirectoryName(asset.path), Settings);
            }

            AssetDatabase.global.LoadSettings(nameof(ServiceVehicleSelector), Settings, new Setting(this));
            log.Info($"Detailed log: {(Settings.DetailedLog ? "on" : "off")}");

            // Before the game registers new vehicles anywhere: at the very start of Modification1.
            updateSystem.UpdateBefore<Systems.VehicleSwapSystem>(SystemUpdatePhase.Modification1);
            updateSystem.UpdateAt<Systems.VehicleChoiceSection>(SystemUpdatePhase.UIUpdate);

            // Message box if Vehicle Controller is active (once per game start; with AVO evo, AVO shows it).
            updateSystem.UpdateAt<Systems.VehicleControllerNotice>(SystemUpdatePhase.UIUpdate);
        }

        public void OnDispose()
        {
            Localization.Unregister();
            if (Settings != null)
            {
                Settings.UnregisterInOptionsUI();
                Settings = null;
            }
        }
    }
}
