using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;

namespace McdfSnapshot.UI;

internal sealed class MainWindow : Window, IDisposable
{
    private static readonly Vector4 Green = new(0.45f, 0.85f, 0.45f, 1f);
    private static readonly Vector4 Red = new(0.95f, 0.45f, 0.45f, 1f);
    private static readonly Vector4 Grey = new(0.65f, 0.65f, 0.65f, 1f);

    private readonly Plugin plugin;
    private readonly FileDialogManager fileDialog = new();
    private string filter = string.Empty;

    public MainWindow(Plugin plugin) : base("MCDF Snapshot###McdfSnapshotMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(420, 320),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public void Dispose() { }

    public override void Draw()
    {
        fileDialog.Draw();
        var cfg = plugin.Configuration;
        var ipc = plugin.Ipc;

        Status("Penumbra", ipc.PenumbraAvailable, true);
        ImGui.SameLine();
        Status("Glamourer", ipc.GlamourerAvailable, true);
        ImGui.SameLine();
        Status("Customize+", ipc.CustomizeAvailable, false);

        // Pasta de saída
        ImGui.TextUnformatted("Salvar em:");
        ImGui.SameLine();
        var folder = cfg.OutputFolder;
        ImGui.SetNextItemWidth(Math.Max(120, ImGui.GetContentRegionAvail().X - 150));
        if (ImGui.InputText("##folder", ref folder, 512))
        {
            cfg.OutputFolder = folder;
            cfg.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Escolher"))
        {
            fileDialog.OpenFolderDialog("Pasta dos MCDF", (ok, path) =>
            {
                if (!ok) return;
                cfg.OutputFolder = path;
                cfg.Save();
            }, cfg.OutputFolder);
        }
        ImGui.SameLine();
        if (ImGui.Button("Abrir"))
        {
            Directory.CreateDirectory(cfg.OutputFolder);
            Process.Start(new ProcessStartInfo(cfg.OutputFolder) { UseShellExecute = true });
        }

        var dist = cfg.MaxDistance;
        ImGui.SetNextItemWidth(160);
        if (ImGui.SliderFloat("Distância máx. (y)", ref dist, 5f, 200f, "%.0f"))
        {
            cfg.MaxDistance = dist;
            cfg.Save();
        }

        ImGui.Separator();

        var snap = plugin.Snapshotter;
        var target = Plugin.TargetManager.Target as IPlayerCharacter;
        using (Disabled(snap.Busy || target == null || !ipc.PenumbraAvailable))
        {
            if (ImGui.Button(target == null ? "Salvar alvo atual (sem alvo)" : $"Salvar alvo atual: {target.Name}"))
                snap.Start(target!);
        }

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##filter", "Filtrar por nome...", ref filter, 64);

        var me = Plugin.ObjectTable.LocalPlayer;
        var players = Plugin.ObjectTable
            .OfType<IPlayerCharacter>()
            .Select(p => (Player: p, Distance: me == null ? 0f : Vector3.Distance(me.Position, p.Position)))
            .Where(x => x.Distance <= cfg.MaxDistance)
            .Where(x => filter.Length == 0 || x.Player.Name.TextValue.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Distance)
            .ToList();

        var footer = ImGui.GetTextLineHeightWithSpacing() * 4;
        if (ImGui.BeginTable("players", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH,
                new Vector2(0, -footer)))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Jogador", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Dist.", ImGuiTableColumnFlags.WidthFixed, 50);
            ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, 70);
            ImGui.TableHeadersRow();

            foreach (var (p, d) in players)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                var world = p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "?";
                ImGui.TextUnformatted($"{p.Name} «{world}»{(p.Address == me?.Address ? " (você)" : string.Empty)}");
                ImGui.TableNextColumn();
                ImGui.TextColored(Grey, $"{d:0}y");
                ImGui.TableNextColumn();
                using (Disabled(snap.Busy || !ipc.PenumbraAvailable))
                {
                    if (ImGui.SmallButton($"Salvar##{p.ObjectIndex}"))
                        snap.Start(p);
                }
            }
            ImGui.EndTable();
        }

        if (snap.LastMessage.Length > 0)
            ImGui.TextColored(snap.LastFailed ? Red : Green, snap.LastMessage);
        else
            ImGui.TextColored(Grey, "O snapshot guarda o visual de agora, como ele aparece na sua tela.");
    }

    private static void Status(string name, bool ok, bool required)
    {
        ImGui.TextColored(ok ? Green : required ? Red : Grey, $"{(ok ? "●" : "○")} {name}");
    }

    private static DisabledScope Disabled(bool disabled) => new(disabled);

    private readonly struct DisabledScope : IDisposable
    {
        private readonly bool active;

        public DisabledScope(bool disabled)
        {
            active = disabled;
            if (active) ImGui.BeginDisabled();
        }

        public void Dispose()
        {
            if (active) ImGui.EndDisabled();
        }
    }
}
