using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface;

namespace McdfSnapshot.UI;

internal sealed partial class MainWindow
{
    private readonly HashSet<PartKind> expandedParts = new();

    private static IPlayerCharacter? FindPlayer(Analysis a) =>
        Plugin.ObjectTable.OfType<IPlayerCharacter>().FirstOrDefault(p =>
            p.Name.TextValue == a.Name && (p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "?") == a.World);

    private void DrawAnalysis()
    {
        var an = plugin.Analyzer;
        var a = an.Current;
        if (a == null)
        {
            PageHeader("Análise", "De onde vem cada parte do visual de alguém: cabelo, corpo, pele, roupa...");
            if (an.Error.Length > 0) Wrap(an.Error, Theme.Danger);
            Widgets.EmptyState(FontAwesomeIcon.Microscope, "Ninguém analisado ainda",
                "Clique na lupa ao lado de um jogador na página Jogadores, ou use /playerdata analisar com alguém na mira.");
            return;
        }

        PageHeader($"{a.Name} «{a.World}»",
            $"Lido às {a.Time:HH:mm:ss} · {a.ModdedFiles} arquivos de mod · {a.ModdedSwaps} trocas de caminho");
        if (an.Error.Length > 0) Wrap(an.Error, Theme.Danger);

        // ---- ações ----
        var player = FindPlayer(a);
        if (Widgets.Button("anRe", FontAwesomeIcon.Sync, "Ler de novo", ButtonKind.Secondary, 0,
                player == null ? "Este jogador não está mais perto de você." : "Lê o visual dele de novo, do jeito que está agora.", player == null))
            plugin.Analyze(player!);
        var hasMods = a.ModdedFiles + a.ModdedSwaps > 0;
        SameLineIf(Widgets.ButtonWidth(FontAwesomeIcon.FileExport, "Exportar tudo (.pmp)"), 8 * S);
        if (Widgets.Button("anAll", FontAwesomeIcon.FileExport, "Exportar tudo (.pmp)", ButtonKind.Primary, 0,
                "Um mod do Penumbra com todos os arquivos de mod que ele está usando agora, mais os ajustes meta (altura, formas do corpo...).",
                an.Exporting || !hasMods))
            an.Export(a, null);

        var inst = cfg.InstallAfterExport;
        SameLineIf(ChipWidth(FontAwesomeIcon.Download, "Instalar no Penumbra"), 12 * S);
        if (Chip("anInst", FontAwesomeIcon.Download, "Instalar no Penumbra", ref inst, Theme.Success,
                "Ligado: depois de exportar, o Penumbra já instala o mod. Desligado: só cria o arquivo .pmp.")) cfg.InstallAfterExport = inst;
        var showAll = cfg.ShowVanillaParts;
        SameLineIf(ChipWidth(FontAwesomeIcon.Eye, "Partes sem mod"), 6 * S);
        if (Chip("anAllParts", FontAwesomeIcon.Eye, "Partes sem mod", ref showAll, Theme.TextDim,
                "Mostra também as partes que estão com os arquivos originais do jogo.")) cfg.ShowVanillaParts = showAll;

        ImGui.Dummy(new Vector2(0, 2 * S));
        DrawIdentifyStatus(a);
        DrawExportResult();

        if (!ImGui.BeginChild("##anParts", ImGui.GetContentRegionAvail(), false)) { ImGui.EndChild(); return; }

        Card("##anBody", () =>
        {
            Widgets.Icon(FontAwesomeIcon.Child, Theme.Violet);
            ImGui.SameLine(0, 8 * S);
            ImGui.TextColored(Theme.Text, "Corpo: " + a.BodyGuess);
            ImGui.SameLine(0, 8 * S);
            Widgets.Pill("palpite", Theme.TextMute);
            Tip("Adivinhado pelos nomes dos arquivos e dos seus mods. Pode errar.");
            ImGui.PushTextWrapPos(0);
            ImGui.TextColored(Theme.TextMute, a.BodyReason);
            ImGui.PopTextWrapPos();
        }, Theme.Violet);

        DrawCPlus(a);

        var parts = a.Parts.Where(p => cfg.ShowVanillaParts || p.Modded > 0).ToList();
        if (parts.Count == 0)
            Widgets.EmptyState(FontAwesomeIcon.CheckCircle, "Nenhum mod", "Tudo o que aparece neste personagem é do jogo.");
        foreach (var part in parts) DrawPart(a, part);

        ImGui.EndChild();
    }

    private void DrawCPlus(Analysis a)
    {
        var an = plugin.Analyzer;
        var available = plugin.Ipc.CustomizeAvailable;
        var p = a.CPlus;
        Card("##anCPlus", () =>
        {
            Widgets.Icon(FontAwesomeIcon.Bone, p != null ? Theme.Teal : Theme.TextMute);
            ImGui.SameLine(0, 8 * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Text, "Customize+");
            ImGui.SameLine(0, 8 * S);
            if (!available) Widgets.Pill("não carregado", Theme.TextMute);
            else if (p == null) Widgets.Pill("sem perfil", Theme.TextMute);
            else
            {
                Widgets.Pill(p.Name, Theme.Teal);
                if (p.Temporary) { ImGui.SameLine(0, 6 * S); Widgets.Muted("(vindo da sincronização)"); }
            }

            if (!available)
            {
                Wrap("Instale ou ative o Customize+ para ler e aplicar perfis.", Theme.TextMute);
                return;
            }
            if (p == null)
            {
                var why = CPlusBridge.LastError.Length > 0 ? $" ({CPlusBridge.LastError})" : string.Empty;
                Wrap("Ele não está com nenhum perfil do Customize+ ativo para você." + why, Theme.TextMute);
                return;
            }

            Wrap("Ossos alterados: altura, proporções, postura. Um perfil feito para outra raça ou corpo pode ficar estranho em você.", Theme.TextMute);
            ImGui.Dummy(new Vector2(0, 2 * S));
            if (Widgets.Button("cpApply", FontAwesomeIcon.UserCheck, "Aplicar em mim", ButtonKind.Secondary, 0,
                    "Coloca este perfil em você como perfil temporário: some ao remover ou ao reiniciar o jogo. Não mexe nos seus perfis salvos.",
                    Plugin.ObjectTable.LocalPlayer == null))
                an.ApplyCPlusToMe(a);
            if (an.CPlusAppliedFrom != null)
            {
                SameLineIf(Widgets.ButtonWidth(FontAwesomeIcon.UserTimes, "Remover de mim"), 6 * S);
                if (Widgets.Button("cpRemove", FontAwesomeIcon.UserTimes, "Remover de mim", ButtonKind.Ghost, 0,
                        $"Tira o perfil de {an.CPlusAppliedFrom} e volta o seu."))
                    an.RemoveCPlusFromMe();
            }
            SameLineIf(Widgets.ButtonWidth(FontAwesomeIcon.Copy, "Copiar código do C+"), 6 * S);
            if (Widgets.Button("cpCopy", FontAwesomeIcon.Copy, "Copiar código do C+", ButtonKind.Ghost, 0,
                    p.ShareCode.Length > 0
                        ? "Mesmo código do botão de exportar do Customize+. Importe na aba Templates para guardar para sempre."
                        : "Não deu para gerar o código nesta versão do Customize+.",
                    p.ShareCode.Length == 0))
                an.CopyCPlusCode(a);

            if (an.CPlusMessage.Length > 0)
                Wrap(an.CPlusMessage, an.CPlusFailed ? Theme.Danger : Theme.Success);
        }, p != null ? Theme.Teal : null);
    }

    private void DrawIdentifyStatus(Analysis a)
    {
        var lib = plugin.Analyzer.Library;
        var known = a.AllEntries.Where(e => e.IsFile).Select(e => (e.GamePath, e.ModName)).Distinct().ToList();
        var recognized = known.Count(k => k.ModName != null);

        if (lib.Building)
        {
            Widgets.Icon(FontAwesomeIcon.Spinner, Theme.Info);
            ImGui.SameLine(0, 8 * S);
            Widgets.Dim("Lendo a lista dos seus mods para comparar...");
        }
        else if (a.Identifying)
        {
            var total = Math.Max(1, a.IdentifyTotal);
            Widgets.Dim($"Comparando com os seus mods... {a.IdentifyDone}/{a.IdentifyTotal}");
            Widgets.Progress(a.IdentifyDone / (float)total, Theme.Info, MathF.Min(Avail, 360 * S));
        }
        else if (lib.Ready)
        {
            Widgets.Icon(FontAwesomeIcon.Search, Theme.TextMute);
            ImGui.SameLine(0, 8 * S);
            Widgets.Dim($"{recognized} de {known.Count} arquivos batem com mods que você tem");
            Tip($"Comparado com {lib.FileCount:N0} arquivos de {lib.ModCount:N0} mods seus (lidos às {lib.BuiltAt:HH:mm}).\n" +
                "Quem usa PlayerSync/Mare recebe os arquivos sem o nome do mod: só dá para reconhecer os mods que você também tem.");
            SameLineIf(Widgets.ButtonWidth(FontAwesomeIcon.Sync, "Reler meus mods"), 10 * S);
            if (Widgets.Button("anLib", FontAwesomeIcon.Sync, "Reler meus mods", ButtonKind.Ghost, 0, "Use depois de instalar ou apagar mods."))
                plugin.Analyzer.RefreshLibrary();
        }
        else if (lib.Error.Length > 0)
        {
            Wrap("Não deu para comparar com os seus mods: " + lib.Error, Theme.Warning);
        }
        ImGui.Dummy(new Vector2(0, 2 * S));
    }

    private void DrawExportResult()
    {
        var an = plugin.Analyzer;
        if (an.ExportMessage.Length == 0) return;
        var color = an.Exporting ? Theme.Info : an.ExportFailed ? Theme.Danger : an.ExportWarnings.Count > 0 ? Theme.Warning : Theme.Success;
        Card("##anExport", () =>
        {
            var icon = an.Exporting ? FontAwesomeIcon.FileExport : an.ExportFailed ? FontAwesomeIcon.Times
                : an.ExportWarnings.Count > 0 ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.Check;
            Widgets.Icon(icon, color);
            ImGui.SameLine(0, 8 * S);
            ImGui.PushTextWrapPos(0);
            ImGui.TextColored(Theme.Text, an.ExportMessage);
            ImGui.PopTextWrapPos();
            foreach (var w in an.ExportWarnings.Take(6)) Wrap("• " + w, Theme.Warning);
            if (!an.Exporting && !an.ExportFailed && an.ExportPath != null && File.Exists(an.ExportPath))
            {
                if (Widgets.Button("anShow", FontAwesomeIcon.FolderOpen, "Mostrar na pasta", ButtonKind.Ghost)) ShowInExplorer(an.ExportPath);
                if (!cfg.InstallAfterExport)
                {
                    ImGui.SameLine(0, 6 * S);
                    if (Widgets.Button("anInstNow", FontAwesomeIcon.Download, "Instalar no Penumbra", ButtonKind.Ghost, 0, null, !plugin.Ipc.PenumbraAvailable))
                        plugin.Ipc.InstallMod(an.ExportPath);
                }
            }
        }, color);
    }

    private void DrawPart(Analysis a, Part part)
    {
        var modded = part.Modded > 0;
        Card($"##part{part.Kind}", () =>
        {
            var rowX = ImGui.GetCursorPosX();
            var rowW = Avail;
            Widgets.Icon(part.Icon, modded ? Theme.Violet : Theme.TextMute);
            ImGui.SameLine(0, 8 * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Text, part.Title);
            ImGui.SameLine(0, 8 * S);
            if (modded)
            {
                var label = part.Files > 0 ? $"{part.Files} arquivos" : string.Empty;
                if (part.Swaps > 0) label += (label.Length > 0 ? " · " : string.Empty) + $"{part.Swaps} trocas";
                Widgets.Pill(label, Theme.Violet, FontAwesomeIcon.Magic);
                if (part.Bytes > 0) { ImGui.SameLine(0, 6 * S); Widgets.Muted(FmtSize(part.Bytes)); }
            }
            else Widgets.Pill("original", Theme.TextMute);

            // botões à direita
            var open = expandedParts.Contains(part.Kind);
            var listLabel = open ? "Esconder" : "Arquivos";
            var lw = Widgets.ButtonWidth(open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, listLabel);
            var ew = modded ? Widgets.ButtonWidth(FontAwesomeIcon.FileExport, "Exportar") + 6 * S : 0;
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX() + 8 * S, rowX + rowW - lw - ew));
            if (modded)
            {
                if (Widgets.Button($"exp{part.Kind}", FontAwesomeIcon.FileExport, "Exportar", ButtonKind.Secondary, 0,
                        $"Um mod do Penumbra só com {part.Title.ToLowerInvariant()}.\nAjustes meta (altura, formas do corpo) só vão no \"Exportar tudo\".",
                        plugin.Analyzer.Exporting))
                    plugin.Analyzer.Export(a, part);
                ImGui.SameLine(0, 6 * S);
            }
            if (Widgets.Button($"lst{part.Kind}", open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, listLabel, ButtonKind.Ghost))
            {
                if (open) expandedParts.Remove(part.Kind); else expandedParts.Add(part.Kind);
                open = !open;
            }

            if (part.Items.Count > 0)
            {
                ImGui.PushTextWrapPos(0);
                ImGui.TextColored(Theme.TextDim, string.Join(" · ", part.Items));
                ImGui.PopTextWrapPos();
            }

            // mods reconhecidos
            var files = part.Entries.Where(e => e.IsFile).ToList();
            if (files.Count > 0 && files.All(e => e.Checked))
            {
                var groups = files.Where(e => e.ModName != null).GroupBy(e => e.ModName!).OrderByDescending(g => g.Count()).ToList();
                var unknown = files.Count(e => e.ModName == null);
                var first = true;
                foreach (var g in groups.Take(6))
                {
                    var w = Widgets.PillSize(g.Key, FontAwesomeIcon.Check).X;
                    if (!first) SameLineIf(w, 6 * S);
                    Widgets.Pill(g.Key, Theme.Success, FontAwesomeIcon.Check);
                    Tip($"{g.Count()} de {files.Count} arquivos desta parte são iguais ao seu mod \"{g.Key}\".");
                    first = false;
                }
                if (groups.Count > 6) { SameLineIf(60 * S, 6 * S); Widgets.Muted($"+{groups.Count - 6} mods"); first = false; }
                if (unknown > 0)
                {
                    var text = groups.Count == 0 ? "nenhum arquivo bate com mods seus" : $"{unknown} não reconhecidos";
                    if (!first) SameLineIf(ImGui.CalcTextSize(text).X, 8 * S);
                    ImGui.AlignTextToFramePadding();
                    Widgets.Muted(text);
                }
            }
            else if (files.Count > 0)
            {
                Widgets.Muted("comparando com os seus mods...");
            }

            if (open) DrawPartFiles(part);
        }, modded ? Theme.Violet : null);
    }

    private void DrawPartFiles(Part part)
    {
        var entries = part.Entries.Where(e => e.IsModded || cfg.ShowVanillaParts)
            .OrderByDescending(e => e.IsModded).ThenBy(e => e.GamePath, StringComparer.Ordinal).ToList();
        if (entries.Count == 0)
        {
            Widgets.Muted("Só arquivos do jogo (ligue \"Partes sem mod\" para ver).");
            return;
        }
        ImGui.Dummy(new Vector2(0, 2 * S));
        if (!ImGui.BeginTable($"##files{part.Kind}", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX)) return;
        ImGui.TableSetupColumn("Arquivo do jogo", ImGuiTableColumnFlags.WidthStretch, 3f);
        ImGui.TableSetupColumn("De onde vem", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("Tamanho", ImGuiTableColumnFlags.WidthFixed, 64 * S);
        ImGui.TableHeadersRow();
        foreach (var e in entries)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextColored(e.IsModded ? Theme.Text : Theme.TextMute, Widgets.Ellipsize(e.GamePath, ImGui.GetContentRegionAvail().X));
            Tip(e.GamePath);

            ImGui.TableNextColumn();
            var w = ImGui.GetContentRegionAvail().X;
            if (e.IsFile)
            {
                var (text, color) = e.ModName != null ? (e.ModName, Theme.Success)
                    : e.Checked ? ("não reconhecido", Theme.TextMute) : ("...", Theme.TextMute);
                ImGui.TextColored(color, Widgets.Ellipsize(text, w));
                Tip(e.ActualPath);
            }
            else if (e.IsSwap)
            {
                ImGui.TextColored(Theme.Info, Widgets.Ellipsize("troca → " + e.ActualPath, w));
                Tip("Usa outro arquivo do jogo no lugar: " + e.ActualPath);
            }
            else
            {
                Widgets.Muted("original");
            }

            ImGui.TableNextColumn();
            if (e.IsFile && e.Size > 0) Widgets.Dim(FmtSize(e.Size));
        }
        ImGui.EndTable();
    }
}
