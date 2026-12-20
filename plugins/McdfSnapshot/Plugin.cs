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
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/playerdata";
    private const string ShortCommand = "/pdata";

    internal static Fonts Fonts { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("McdfSnapshot");
    private readonly MainWindow mainWindow;

    internal Configuration Configuration { get; }
    internal Ipc Ipc { get; }
    internal Snapshotter Snapshotter { get; }
    internal ModScanner Scanner { get; }
    internal ModLibrary Library { get; }
    internal Analyzer Analyzer { get; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Theme.Configure(Configuration.AccentColor, Configuration.BackgroundColor, Configuration.WindowOpacity, Configuration.UiScale);
        Fonts = new Fonts(Configuration.UiScale);

        Ipc = new Ipc(PluginInterface);
        Snapshotter = new Snapshotter(Ipc, Configuration);
        Scanner = new ModScanner(Ipc);
        Library = new ModLibrary();
        Analyzer = new Analyzer(Ipc, Configuration, Library, Snapshotter);

        mainWindow = new MainWindow(this);
        windowSystem.AddWindow(mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Abre a janela. \"salvar\" salva o MCDF do seu alvo; \"analisar\" mostra os mods dele.",
        });
        CommandManager.AddHandler(ShortCommand, new CommandInfo(OnCommand)
        {
            HelpMessage = "Atalho para /playerdata.",
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi += OpenSettings;
        Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenSettings;

        windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(ShortCommand);
        Fonts.Dispose();
    }

    public void ToggleMain() => mainWindow.Toggle();

    private void OpenSettings() => mainWindow.OpenSettings();

    private void OnUpdate(IFramework _)
    {
        if (mainWindow.IsOpen)
            Scanner.Tick();
    }

    /// <summary>Começa o snapshot de um jogador: pergunta o nome ou salva direto, conforme a configuração.</summary>
    internal void Snapshot(IPlayerCharacter player)
    {
        if (Snapshotter.Busy)
            return;
        if (Snapshotter.Capture(player) is not { } snap)
        {
            mainWindow.IsOpen = true;
            return;
        }
        if (Configuration.AskFileName)
        {
            mainWindow.IsOpen = true;
            mainWindow.AskName(snap);
        }
        else
        {
            Snapshotter.Save(snap, Snapshotter.FileNameFor(snap));
        }
    }

    /// <summary>Analisa um jogador e abre a página de análise.</summary>
    internal void Analyze(IPlayerCharacter player)
    {
        Analyzer.Analyze(player);
        mainWindow.IsOpen = true;
        mainWindow.OpenAnalysis();
    }

    private void OnCommand(string command, string args)
    {
        var arg = args.Trim().ToLowerInvariant();
        if (arg is "analisar" or "analise" or "a")
        {
            if (TargetManager.Target is IPlayerCharacter target)
                Analyze(target);
            else
                ChatGui.PrintError("[Player Data] Mire em um jogador primeiro.");
            return;
        }
        if (arg is "salvar" or "s" or "alvo" or "target" or "t")
        {
            if (TargetManager.Target is IPlayerCharacter pc)
                Snapshot(pc);
            else
                ChatGui.PrintError("[Player Data] Mire em um jogador primeiro.");
            return;
        }
        ToggleMain();
    }
}
