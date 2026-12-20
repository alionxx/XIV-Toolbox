using Dalamud.Game.ClientState.Objects.SubKinds;
using Newtonsoft.Json.Linq;

namespace McdfSnapshot;

/// <summary>Faz a análise de um jogador, reconhece os mods e exporta como mod do Penumbra.</summary>
internal sealed class Analyzer(Ipc ipc, Configuration config, ModLibrary library, Snapshotter snapshotter)
{
    private volatile bool exporting;

    public Analysis? Current { get; private set; }
    public string Error { get; private set; } = string.Empty;

    public bool Exporting => exporting;
    public string ExportMessage { get; private set; } = string.Empty;
    public List<string> ExportWarnings { get; private set; } = [];
    public bool ExportFailed { get; private set; }
    public string? ExportPath { get; private set; }

    public ModLibrary Library => library;

    /// <summary>Lê o jogador agora. Precisa rodar na thread do jogo.</summary>
    public bool Analyze(IPlayerCharacter player)
    {
        try
        {
            if (!ipc.PenumbraAvailable)
                throw new InvalidOperationException("Penumbra não está carregado.");
            var index = player.ObjectIndex;
            var tree = ipc.GetResourceTree(index)
                ?? throw new InvalidOperationException("O Penumbra não devolveu nada para este personagem (ele está sendo desenhado?).");
            var analysis = Analysis.Build(player.Name.TextValue, player.HomeWorld.ValueNullable?.Name.ExtractText() ?? "?",
                index, tree, ipc.GetMetaManipulations(index));
            analysis.CPlus = ipc.GetCustomizePlusProfile(player);
            Current = analysis;
            Error = string.Empty;

            if (!library.Ready && !library.Building)
                library.Build(ipc.GetModDirectory(), ipc.GetModList());
            Identify(analysis);
            return true;
        }
        catch (Exception ex)
        {
            Error = $"Falha ao analisar {player.Name}: {ex.Message}";
            Plugin.Log.Error(ex, "Falha ao analisar");
            return false;
        }
    }

    // ===================== Customize+ =====================
    /// <summary>De quem é o perfil do C+ aplicado em você agora (por este plugin), ou null.</summary>
    public string? CPlusAppliedFrom { get; private set; }
    public string CPlusMessage { get; private set; } = string.Empty;
    public bool CPlusFailed { get; private set; }

    /// <summary>Aplica o perfil do C+ dele em você, como perfil temporário. Thread do jogo.</summary>
    public void ApplyCPlusToMe(Analysis a)
    {
        if (a.CPlus is not { } p || Plugin.ObjectTable.LocalPlayer is not { } me) return;
        var ec = ipc.ApplyCustomizePlus(me.ObjectIndex, p.Json);
        CPlusFailed = ec != 0;
        if (ec == 0)
        {
            CPlusAppliedFrom = a.Name;
            CPlusMessage = $"Perfil do C+ de {a.Name} aplicado em você até remover ou reiniciar o jogo.";
        }
        else CPlusMessage = $"O Customize+ recusou aplicar o perfil (código {ec}).";
    }

    public void RemoveCPlusFromMe()
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me) return;
        var ec = ipc.RemoveCustomizePlus(me.ObjectIndex);
        CPlusFailed = ec != 0 && ec != 3; // 3 = não havia perfil temporário
        CPlusMessage = CPlusFailed ? $"O Customize+ não removeu o perfil (código {ec})." : "Perfil temporário removido; voltou o seu.";
        if (!CPlusFailed) CPlusAppliedFrom = null;
    }

    public void CopyCPlusCode(Analysis a)
    {
        if (a.CPlus is not { ShareCode.Length: > 0 } p) return;
        Dalamud.Bindings.ImGui.ImGui.SetClipboardText(p.ShareCode);
        CPlusFailed = false;
        CPlusMessage = "Código copiado. No Customize+, abra a aba Templates e importe da área de transferência.";
    }

    /// <summary>Relê a lista de mods instalados (thread do jogo) e reconhece de novo.</summary>
    public void RefreshLibrary()
    {
        library.ClearCache();
        var task = library.Build(ipc.GetModDirectory(), ipc.GetModList());
        if (Current is { } a)
            task.ContinueWith(_ => Identify(a, force: true));
    }

    private void Identify(Analysis a, bool force = false)
    {
        var entries = a.AllEntries.Where(e => e.IsFile && (force || !e.Checked)).ToList();
        foreach (var e in entries)
        {
            try { e.Size = new FileInfo(e.ActualPath).Length; }
            catch { }
        }
        a.IdentifyTotal = entries.Count;
        a.IdentifyDone = 0;
        a.Identifying = true;
        Task.Run(async () =>
        {
            try
            {
                // espera a biblioteca, se ela ainda está sendo lida
                while (library.Building) await Task.Delay(200);
                var byFile = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in entries)
                {
                    if (!byFile.TryGetValue(e.ActualPath, out var name))
                        byFile[e.ActualPath] = name = library.Identify(e.ActualPath);
                    e.ModName = name;
                    e.Checked = true;
                    a.IdentifyDone++;
                }
                a.GuessBody();
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, "Falha ao reconhecer os mods");
            }
            finally
            {
                a.Identifying = false;
            }
        });
    }

    public string ExportPathFor(Analysis a, Part? part)
    {
        var baseName = Snapshotter.Sanitize(snapshotter.FileNameFor(
            new CharacterSnapshot { Name = a.Name, World = a.World, Time = a.Time }));
        var suffix = part == null ? "completo" : Snapshotter.Sanitize(part.Title.ToLowerInvariant());
        return Path.Combine(config.OutputFolder, "Mods", $"{baseName}_{suffix}.pmp");
    }

    /// <summary>Exporta o personagem inteiro (part = null) ou só uma parte como .pmp.</summary>
    public void Export(Analysis a, Part? part)
    {
        if (exporting) return;
        exporting = true;
        var path = ExportPathFor(a, part);
        var title = part?.Title ?? "completo";
        var entries = (part != null ? part.Entries : a.AllEntries).Where(e => e.IsModded).ToList();
        var install = config.InstallAfterExport;
        ReportExport($"Exportando {a.Name} ({title})...", false, []);

        Task.Run(async () =>
        {
            try
            {
                var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var swaps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in entries)
                {
                    if (e.IsFile) files.TryAdd(e.GamePath, e.ActualPath);
                    else swaps.TryAdd(e.GamePath, e.ActualPath);
                }

                var warnings = new List<string>();
                JArray? meta = null;
                if (part == null)
                {
                    meta = Pmp.ConvertMeta(a.Meta, out var metaError);
                    if (meta == null)
                        warnings.Add($"Ajustes meta (altura, formas do corpo, visibilidade de partes) ficaram de fora: {metaError}");
                }

                var known = entries.Where(e => e.ModName != null).GroupBy(e => e.ModName!).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
                var description = $"Capturado de {a.Name} @ {a.World} em {a.Time:dd/MM/yyyy HH:mm} pelo MCDF Snapshot ({title})."
                    + (known.Count > 0 ? "\n\nArquivos iguais a mods seus: " + string.Join(", ", known) + "." : string.Empty);

                var r = Pmp.Write(path, $"{a.Name} - {title}", description, files, swaps, meta);
                warnings.AddRange(r.Warnings);
                ExportPath = r.Path;

                var installed = false;
                if (install)
                {
                    installed = await Plugin.Framework.RunOnFrameworkThread(() => ipc.InstallMod(r.Path));
                    if (!installed) warnings.Add("O Penumbra não aceitou instalar o arquivo; instale o .pmp manualmente.");
                }

                var metaText = r.Meta > 0 ? $" · {r.Meta} ajustes meta" : string.Empty;
                ReportExport($"{Path.GetFileName(r.Path)} · {r.Files} arquivos · {r.Swaps} trocas{metaText} · {r.Bytes / 1024.0 / 1024.0:0.0} MB"
                             + (installed ? " · enviado ao Penumbra" : string.Empty), false, warnings);
                Plugin.ChatGui.Print($"[MCDF Snapshot] Mod exportado: {r.Path}");
            }
            catch (Exception ex)
            {
                ReportExport($"Falha ao exportar: {ex.Message}", true, []);
                Plugin.Log.Error(ex, "Falha ao exportar o .pmp");
            }
            finally
            {
                exporting = false;
            }
        });
    }

    private void ReportExport(string message, bool failed, List<string> warnings)
    {
        ExportMessage = message;
        ExportFailed = failed;
        ExportWarnings = warnings;
    }
}
