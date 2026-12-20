using Dalamud.Game.ClientState.Objects.SubKinds;

namespace McdfSnapshot;

/// <summary>Lê o visual de um personagem (na hora do clique) e grava o .mcdf em segundo plano.</summary>
internal sealed class Snapshotter(Ipc ipc, Configuration config)
{
    private volatile bool busy;

    public bool Busy => busy;
    public string LastMessage { get; private set; } = string.Empty;
    public List<string> LastWarnings { get; private set; } = [];
    public bool LastFailed { get; private set; }
    public string? LastPath { get; private set; }
    public DateTime LastTime { get; private set; }

    /// <summary>Lê agora o visual do personagem. Precisa rodar na thread do jogo.</summary>
    public CharacterSnapshot? Capture(IPlayerCharacter player)
    {
        try
        {
            return Collect(player);
        }
        catch (Exception ex)
        {
            Report($"Falha ao ler {player.Name}: {ex.Message}", failed: true, []);
            Plugin.Log.Error(ex, "Falha ao ler o personagem");
            return null;
        }
    }

    /// <summary>Lê e salva direto com o nome do modelo.</summary>
    public void CaptureAndSave(IPlayerCharacter player)
    {
        if (Capture(player) is { } snap)
            Save(snap, FileNameFor(snap));
    }

    public string FileNameFor(CharacterSnapshot snap)
    {
        var now = snap.Time;
        var name = (string.IsNullOrWhiteSpace(config.FileNameTemplate) ? "{nome}_{mundo}_{data}-{hora}" : config.FileNameTemplate)
            .Replace("{nome}", snap.Name, StringComparison.OrdinalIgnoreCase)
            .Replace("{mundo}", snap.World, StringComparison.OrdinalIgnoreCase)
            .Replace("{data}", now.ToString("yyyyMMdd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{hora}", now.ToString("HHmmss"), StringComparison.OrdinalIgnoreCase);
        return Sanitize(name);
    }

    public string PathFor(string fileName)
    {
        fileName = Sanitize(fileName.Trim());
        if (fileName.EndsWith(".mcdf", StringComparison.OrdinalIgnoreCase))
            fileName = fileName[..^5];
        if (fileName.Length == 0)
            fileName = "snapshot";
        return Path.Combine(config.OutputFolder, fileName + ".mcdf");
    }

    public void Save(CharacterSnapshot snap, string fileName)
    {
        if (busy)
            return;

        var path = PathFor(fileName);
        var description = $"{snap.Name} @ {snap.World} - {snap.Time:yyyy-MM-dd HH:mm}";

        busy = true;
        Report($"Salvando {snap.Name} ({snap.Files.Count} arquivos)...", failed: false, []);
        Task.Run(() =>
        {
            try
            {
                var r = Mcdf.Write(snap, path, description);
                LastPath = r.Path;
                Report($"{Path.GetFileName(r.Path)} · {r.Files} arquivos · {r.Swaps} trocas · {r.Bytes / 1024.0 / 1024.0:0.0} MB", failed: false, r.Warnings);
                Plugin.ChatGui.Print($"[MCDF Snapshot] {snap.Name} salvo em {r.Path}");
            }
            catch (Exception ex)
            {
                Report($"Falha ao gravar: {ex.Message}", failed: true, []);
                Plugin.Log.Error(ex, "Falha ao gravar o MCDF");
            }
            finally
            {
                busy = false;
            }
        });
    }

    private CharacterSnapshot Collect(IPlayerCharacter player)
    {
        if (!ipc.PenumbraAvailable)
            throw new InvalidOperationException("Penumbra não está carregado.");

        var index = player.ObjectIndex;
        var snap = new CharacterSnapshot
        {
            Name = player.Name.TextValue,
            World = player.HomeWorld.ValueNullable?.Name.ExtractText() ?? "?",
            Time = DateTime.Now,
        };

        var resources = ipc.GetResourcePaths(index)
            ?? throw new InvalidOperationException("O Penumbra não devolveu nada para este personagem (ele está sendo desenhado?).");
        Mcdf.AddResources(snap, resources);
        snap.ManipulationData = ipc.GetMetaManipulations(index);

        if (ipc.GlamourerAvailable)
        {
            snap.GlamourerData = ipc.GetGlamourerState(index, out var ec) ?? string.Empty;
            if (snap.GlamourerData.Length == 0)
                snap.Warnings.Add($"Glamourer não entregou o visual ({ec}); o MCDF terá só os arquivos.");
        }
        else
        {
            snap.Warnings.Add("Glamourer não está carregado; o MCDF terá só os arquivos.");
        }

        snap.CustomizePlusData = ipc.GetCustomizePlus(player);

        if (snap.Files.Count == 0 && snap.Swaps.Count == 0)
            snap.Warnings.Add("Nenhum mod encontrado neste personagem (só arquivos do jogo).");
        return snap;
    }

    private void Report(string message, bool failed, List<string> warnings)
    {
        LastMessage = message;
        LastFailed = failed;
        LastWarnings = warnings;
        LastTime = DateTime.Now;
    }

    public static string Sanitize(string s)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(s.Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray());
    }
}
