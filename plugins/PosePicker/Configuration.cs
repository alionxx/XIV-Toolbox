using Dalamud.Configuration;

namespace PosePicker;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>"en" = inglês (padrão), "pt-BR" = português.</summary>
    public string Language { get; set; } = "en";

    // ---------- janela ----------
    public bool LockPosition { get; set; }

    /// <summary>Mostra também as poses em pé e com a arma em punho (não só sentado/deitado).</summary>
    public bool ShowStanding { get; set; } = true;

    /// <summary>Some com a janela quando não há variantes para escolher.</summary>
    public bool HideWhenNothing { get; set; }

    /// <summary>Espera entre um /cpose e o próximo, em milissegundos.</summary>
    public int StepDelayMs { get; set; } = 600;

    /// <summary>Nomes próprios das poses. Chave: "TipoDePose:índice" (índice começa em 0).</summary>
    public Dictionary<string, string> PoseNames { get; set; } = new();

    // ---------- aparência (igual aos outros plugins) ----------
    public uint AccentColor { get; set; } = 0x9A7CF0;
    public uint BackgroundColor { get; set; } = 0x12141A;
    public float WindowOpacity { get; set; } = 0.92f;
    public float UiScale { get; set; } = 0.85f;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
