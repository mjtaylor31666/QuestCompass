using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace QuestCompass;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface Pi { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static IClientState Client { get; private set; } = null!;
    [PluginService] internal static IPlayerState Player { get; private set; } = null!;
    [PluginService] internal static IUnlockState Unlocks { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Conditions { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("QuestCompass");
    private readonly MainWindow main;

    public Plugin()
    {
        var bridge = new WigglyBridge();
        QueueConfiguration configuration;
        try { configuration = Pi.GetPluginConfig() as QueueConfiguration ?? new(); }
        catch (Exception e)
        {
            Log.Error(e, "Quest queue configuration could not be loaded");
            configuration = new();
        }
        if (configuration.Upgrade())
        {
            try { Pi.SavePluginConfig(configuration); }
            catch (Exception e) { Log.Error(e, "Could not save upgraded Smart Queue settings"); }
        }
        main = new MainWindow(new QuestScanner(bridge), bridge, configuration);
        windows.AddWindow(main);
        Commands.AddHandler("/qcompass", new CommandInfo((_, _) => main.Toggle())
        {
            HelpMessage = "Open Quest Compass",
        });
        Framework.Update += main.OnFrameworkUpdate;
        Pi.UiBuilder.Draw += windows.Draw;
        Pi.UiBuilder.OpenMainUi += main.Toggle;
    }

    public void Dispose()
    {
        Framework.Update -= main.OnFrameworkUpdate;
        Pi.UiBuilder.Draw -= windows.Draw;
        Pi.UiBuilder.OpenMainUi -= main.Toggle;
        Commands.RemoveHandler("/qcompass");
        windows.RemoveAllWindows();
    }
}
