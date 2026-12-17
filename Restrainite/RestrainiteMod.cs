using System.Net;
using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;
using Restrainite.Patches;

namespace Restrainite;

public class RestrainiteMod : ResoniteMod
{
    public const string LogReportUrl =
        "Please report this to Restrainite (https://github.com/Restrainite/Restrainite/issues):";

    public const string LatestVersionUrl = "https://restrainite.github.io/latest_version.txt";

    internal static readonly Configuration Configuration = new();

    public override string Name => "Restrainite";
    public override string Author => "SnepDrone Zenuru";

    public static Version AssemblyVersion => typeof(RestrainiteMod).Assembly.GetName().Version ?? new Version(0, 0, 0);
    public override string Version => $"{AssemblyVersion.Major}.{AssemblyVersion.Minor}.{AssemblyVersion.Build}";

    public override string Link => "https://restrainite.github.io";

    internal static bool SuccessfullyPatched { get; set; } = true;

    public override void DefineConfiguration(ModConfigurationDefinitionBuilder builder)
    {
        Configuration.DefineConfiguration(builder);
    }

    /*
     * There are more graceful ways to handle incompatible configs, but this is the simplest.
     * Default is ERROR (prevents saving), CLOBBER overwrites the config file.
     */
    public override IncompatibleConfigurationHandlingOption HandleIncompatibleConfigurationVersions(
        Version serializedVersion, Version definedVersion)
    {
        if (serializedVersion.Major is 2 or 3 or 4 && definedVersion.Major is 2 or 3 or 4)
            return IncompatibleConfigurationHandlingOption.FORCELOAD;
        return IncompatibleConfigurationHandlingOption.CLOBBER;
    }

    public override void OnEngineInit()
    {
        Configuration.Init(GetConfiguration());

        Engine.Current.RunPostInit(() => 
            Engine.Current.WorldManager.WorldAdded += OnUserspaceCreated
        );

        PatchResonite();

        InitializePatches();
    }

    private static void PatchResonite()
    {
        var harmony = new Harmony("Restrainite.Restrainite");

        AccessTools.GetTypesFromAssembly(typeof(RestrainiteMod).Assembly)
            .Do<Type>(type =>
            {
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (Exception ex)
                {
                    Error($"{LogReportUrl} Failed to patch {type.FullName}: {ex}");
                    SuccessfullyPatched = false;
                }
            });
    }

    private static void InitializePatches()
    {
        MaximumVoiceMode.Initialize();
        PreventGrabbing.Initialize();
        PreventOpeningContextMenu.Initialize();
        PreventOpeningDash.Initialize();
        PreventLaserTouch.Initialize();
        PreventUserScaling.Initialize();
        ShowOrHideUserAvatars.Initialize();
        DisableNameplates.Initialize();
        ShowOrHideDashScreens.Initialize();
        PreventHearing.Initialize();
        MaximumHearingDistance.Initialize();
        PreventReading.Initialize();
        TrackerMovementSpeed.Initialize();
        SetBusyStatus.Initialize();
        PreventEditMode.Initialize();
        PreventLeavingAnchors.Initialize();
    }

    /*
     * WorldManager isn't created by OnEngineInit, and Userspace is created after OnEngineReady
     * Userspace is always the first world created
     */
    private void OnUserspaceCreated(World userspaceWorld)
    {
        Engine.Current.WorldManager.WorldAdded -= OnUserspaceCreated;

        if (Configuration.CheckForUpdates)
        {
            userspaceWorld.RunInUpdates(7, () => Task.Run(CheckForUpdatesAndNotify));
        }
        else
        {
            Warn("Skipping update check because it has been disabled");
        }
    }

    private async Task CheckForUpdatesAndNotify()
    {
        Msg("Running update check");

        try
        {
            using var response = await Engine.Current.Cloud.SafeHttpClient.GetAsync(LatestVersionUrl);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                Error($"Update check request failed! (HTTP {(int)response.StatusCode})");
                return;
            }

            var latestVersion = System.Version.Parse(await response.Content.ReadAsStringAsync());
            Msg($"Latest version is: {latestVersion}");
            if (latestVersion > AssemblyVersion && Configuration.ShouldShowUpdateNotification(latestVersion))
            {
                Userspace.UserspaceWorld.DisplayNotice(
                    "Restrainite Update Available",
                    $"""
                    You are running an outdated version of Restrainite: {Version}.
                    
                    <b>The latest release is version <u>{latestVersion}</u>.</b> Please update if you are experiencing issues before reporting bugs!
                    
                    <size=75%><i>This pop-up can be disabled in the mod's settings.<i></size>
                    """,
                    OfficialAssets.Graphics.Icons.General.BoxOut);
            }
        }
        catch (Exception e)
        {
            Error($"Update check threw exception! ({e.Message})\n\t{e.StackTrace}");
        }
    }
}