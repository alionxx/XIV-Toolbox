using Dalamud.Configuration;

namespace McdfSnapshot;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // ---------- arquivos ----------
    public string OutputFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MCDF Snapshots");

    /// <summary>Modelo do nome do arquivo. Marcadores: {nome} {mundo} {data} {hora}.</summary>
    public string FileNameTemplate { get; set; } = "{nome}_{mundo}_{data}-{hora}";

    /// <summary>Mostra a janela para confirmar/editar o nome antes de salvar.</summary>
    public bool AskFileName { get; set; } = true;

    // ---------- análise e exportação de mods ----------
    /// <summary>Depois de exportar o .pmp, manda o Penumbra instalar.</summary>
    public bool InstallAfterExport { get; set; } = true;

    /// <summary>Mostra também as partes que estão sem mod.</summary>
    public bool ShowVanillaParts { get; set; }

    // ---------- filtros da lista ----------
    public float MaxDistance { get; set; } = 50f;
    public bool OnlyFriends { get; set; }
    public bool OnlyParty { get; set; }
    public bool OnlyFreeCompany { get; set; }
    public bool OnlyModded { get; set; }
    public bool HideSelf { get; set; }

    /// <summary>"" = todos os mundos; "@mine" = o meu; outro texto = nome do mundo.</summary>
    public string WorldFilter { get; set; } = string.Empty;

    /// <summary>"dist" ou "name".</summary>
    public string SortMode { get; set; } = "dist";

    // ---------- aparência (igual aos outros plugins) ----------
    public uint AccentColor { get; set; } = 0xF29B92;
    public uint BackgroundColor { get; set; } = 0x12141A;
    public float WindowOpacity { get; set; } = 1f;
    public float UiScale { get; set; } = 1f;
    public string SidebarMode { get; set; } = "auto";

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
