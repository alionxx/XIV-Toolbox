using Dalamud.Configuration;

namespace FightLog;

/// <summary>Salvo em %AppData%\XIVLauncher\pluginConfigs\FightLog.json. As lutas ficam à parte, em FightLog\fights.json.</summary>
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // null até a primeira vez: uma lista já preenchida aqui seria somada à salva ao carregar
    public List<Rules>? Venues { get; set; }
    public string LastVenue { get; set; } = "";
    public string MyName { get; set; } = "";          // vazio = nome do personagem

    public ExtraRoll Extra { get; set; } = ExtraRoll.Ignore;
    public bool ReadRandom { get; set; } = true;
    public bool ReadDice { get; set; } = true;
    public bool Announce { get; set; } = true;

    /// <summary>Abrir a janelinha de HP quando uma luta começa.</summary>
    public bool MiniWindow { get; set; } = true;

    /// <summary>Sons da barra de LB do jogo quando entra um block e quando ela enche.</summary>
    public bool LimitSounds { get; set; } = true;

    // narrador
    /// <summary>"Também vou anunciar": a última escolha na aba Luta.</summary>
    public bool AlsoAnnounce { get; set; }
    public string ShoutChannel { get; set; } = "/sh";
    public string ShoutScore { get; set; } = Announcer.DefaultScore;
    // até a 0.5.2 o placar eram dois textos: só lidos, para migrar
    public string? ShoutHp { get; set; }
    public string? ShoutBlocks { get; set; }

    // aparência
    public uint AccentColor { get; set; } = 0xE0AE4C;
    public uint BackgroundColor { get; set; } = 0x12141A;
    public float WindowOpacity { get; set; } = 1f;
    public float UiScale { get; set; } = 1f;
    public string SidebarMode { get; set; } = "auto"; // auto | full | compact
    public string Language { get; set; } = "en";      // en | pt-BR

    /// <summary>Junta os dois textos antigos em um, se alguém os tinha mudado.</summary>
    public void Migrate()
    {
        if (ShoutHp == null && ShoutBlocks == null) return;
        var (hp, blocks) = (ShoutHp?.Trim() ?? "", ShoutBlocks?.Trim() ?? "");
        var original = hp == "{1} {hp1}hp | {2} {hp2}hp" && blocks == "{1} {blocks1} | {2} {blocks2} | Round {round}";
        if (!original && hp + blocks != "") ShoutScore = string.Join(" | ", new[] { hp, blocks }.Where(x => x != ""));
        ShoutHp = ShoutBlocks = null;
    }

    bool dirty;
    DateTime changedAt;

    public void Save()
    {
        dirty = false;
        Plugin.PluginInterface.SavePluginConfig(this);
    }

    /// <summary>Para campos digitados: salva um segundo depois da última mudança, não a cada tecla.</summary>
    public void Changed() { dirty = true; changedAt = DateTime.UtcNow; }

    public void AutoSave()
    {
        if (dirty && DateTime.UtcNow - changedAt > TimeSpan.FromSeconds(1)) Save();
    }
}
