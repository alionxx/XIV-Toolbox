using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using PosePicker.UI;

namespace PosePicker;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/poses";

    internal static Fonts Fonts { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("PosePicker");
    private readonly PickerWindow pickerWindow;
    private readonly SettingsWindow settingsWindow;

    internal Configuration Configuration { get; }
    internal PoseService Poses { get; }

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Loc.Lang = Configuration.Language;
        Theme.Configure(Configuration.AccentColor, Configuration.BackgroundColor, Configuration.WindowOpacity, Configuration.UiScale);
        Fonts = new Fonts(Configuration.UiScale);

        Poses = new PoseService(Configuration);

        pickerWindow = new PickerWindow(this);
        settingsWindow = new SettingsWindow(this);
        windowSystem.AddWindow(pickerWindow);
        windowSystem.AddWindow(settingsWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = Loc.T("Abre a janela. \"/poses 2\" vai para a pose 2; \"/poses config\" abre as configurações."),
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleSettings;
        Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMain;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleSettings;

        windowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        Fonts.Dispose();
    }

    public void ToggleMain() => pickerWindow.Toggle();

    public void ToggleSettings() => settingsWindow.Toggle();

    private void OnUpdate(IFramework _)
    {
        // o comando "/poses N" funciona mesmo com a janela fechada
        if (pickerWindow.IsOpen || Poses.Target != null || commandRequest >= 0)
        {
            if (commandRequest >= 0)
            {
                Poses.Tick();
                var n = commandRequest;
                commandRequest = -1;
                if (!Poses.HasChoices)
                    ChatGui.PrintError(Loc.T("[Pose Picker] Não há variantes para escolher agora."));
                else if (n >= Poses.Count)
                    ChatGui.PrintError(Loc.F("[Pose Picker] Esta pose só tem {0} variante(s).", Poses.Count));
                else
                    Poses.Request(n);
            }
            Poses.Tick();
        }
    }

    private int commandRequest = -1;

    private void OnCommand(string command, string args)
    {
        var arg = args.Trim().ToLowerInvariant();
        if (arg is "config" or "settings" or "cfg")
        {
            ToggleSettings();
            return;
        }
        if (int.TryParse(arg, out var n) && n >= 1)
        {
            commandRequest = n - 1;
            return;
        }
        ToggleMain();
    }
}
