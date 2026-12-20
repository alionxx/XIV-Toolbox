using System.Linq;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using McdfSnapshot.UI;

namespace McdfSnapshot;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITargetManager TargetManager { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/mcdfsnap";

    private readonly WindowSystem windowSystem = new("McdfSnapshot");
    private readonly MainWindow mainWindow;

    internal Configuration Configuration { get; }
    internal Ipc Ipc { get; }
    internal Snapshotter Snapshotter { get; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Ipc = new Ipc(PluginInterface);
        Snapshotter = new Snapshotter(Ipc, Configuration);

        mainWindow = new MainWindow(this);
        windowSystem.AddWindow(mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Abre a janela. \"/mcdfsnap alvo\" salva o MCDF do seu alvo atual.",
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMain;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMain;

        mainWindow.Dispose();
        windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
    }

    public void ToggleMain() => mainWindow.Toggle();

    private void OnCommand(string command, string args)
    {
        var arg = args.Trim().ToLowerInvariant();
        if (arg is "alvo" or "target" or "t")
        {
            if (TargetManager.Target is IPlayerCharacter pc)
                Snapshotter.Start(pc);
            else
                ChatGui.PrintError("[MCDF Snapshot] Mire em um jogador primeiro.");
            return;
        }
        ToggleMain();
    }
}
