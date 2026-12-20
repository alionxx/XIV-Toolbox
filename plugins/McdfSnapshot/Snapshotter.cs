using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace McdfSnapshot;

internal sealed class Snapshotter(Ipc ipc, Configuration config)
{
    private volatile bool busy;

    public bool Busy => busy;
    public string LastMessage { get; private set; } = string.Empty;
    public bool LastFailed { get; private set; }

    /// <summary>Começa o snapshot; a leitura é feita agora (thread do jogo) e a gravação em segundo plano.</summary>
    public void Start(IPlayerCharacter player)
    {
        if (busy)
            return;

        CharacterSnapshot snap;
        try
        {
            snap = Collect(player);
        }
        catch (Exception ex)
        {
            Report($"Falha ao ler {player.Name}: {ex.Message}", failed: true);
            Plugin.Log.Error(ex, "Falha ao ler o personagem");
            return;
        }

        var path = Path.Combine(config.OutputFolder, $"{Sanitize(snap.Name)}_{Sanitize(snap.World)}_{DateTime.Now:yyyyMMdd-HHmmss}.mcdf");
        var description = $"{snap.Name} @ {snap.World} - {DateTime.Now:yyyy-MM-dd HH:mm}";

        busy = true;
        LastFailed = false;
        LastMessage = $"Salvando {snap.Name} ({snap.Files.Count} arquivos)...";
        Task.Run(() =>
        {
            try
            {
                var r = Mcdf.Write(snap, path, description);
                var msg = $"Salvo: {Path.GetFileName(r.Path)} — {r.Files} arquivos, {r.Swaps} trocas, {r.Bytes / 1024.0 / 1024.0:0.0} MB.";
                if (r.Warnings.Count > 0)
                    msg += "\nAvisos:\n- " + string.Join("\n- ", r.Warnings.Take(8));
                Report(msg, failed: false);
                Plugin.ChatGui.Print($"[MCDF Snapshot] {snap.Name} salvo em {r.Path}");
            }
            catch (Exception ex)
            {
                Report($"Falha ao gravar: {ex.Message}", failed: true);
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

        snap.CustomizePlusData = ipc.GetCustomizePlus(index);

        if (snap.Files.Count == 0 && snap.Swaps.Count == 0)
            snap.Warnings.Add("Nenhum mod encontrado neste personagem (só arquivos do jogo).");
        return snap;
    }

    private void Report(string message, bool failed)
    {
        LastMessage = message;
        LastFailed = failed;
    }

    private static string Sanitize(string s)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(s.Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray());
    }
}
