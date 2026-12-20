using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using PoseType = FFXIVClientStructs.FFXIV.Client.Game.Control.EmoteController.PoseType;

namespace PosePicker.UI;

/// <summary>Janela pequena de canto: lista as variantes da pose atual e troca com um clique.</summary>
internal sealed class PickerWindow : Window
{
    private const ImGuiWindowFlags BaseFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
        ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing;

    private readonly Plugin plugin;
    private readonly Configuration cfg;
    private IDisposable? bodyFont;
    private bool placed;

    private static float S => Theme.Scale;

    public PickerWindow(Plugin plugin)
        : base("Pose Picker###PosePickerMain", BaseFlags)
    {
        this.plugin = plugin;
        cfg = plugin.Configuration;
        RespectCloseHotkey = false;
    }

    public override bool DrawConditions() =>
        !cfg.HideWhenNothing || plugin.Poses.HasChoices || plugin.Poses.Target != null;

    public override void PreDraw()
    {
        Loc.Lang = cfg.Language;
        Theme.Configure(cfg.AccentColor, cfg.BackgroundColor, cfg.WindowOpacity, cfg.UiScale);
        Plugin.Fonts.EnsureScale(cfg.UiScale);
        Flags = cfg.LockPosition ? BaseFlags | ImGuiWindowFlags.NoMove : BaseFlags;

        // primeira vez: perto do canto direito da tela
        if (!placed)
        {
            placed = true;
            var vp = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(vp.WorkPos + new Vector2(vp.WorkSize.X - 260 * S, vp.WorkSize.Y * 0.3f), ImGuiCond.FirstUseEver);
        }

        Theme.Push();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 10) * S);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 4) * S);
        bodyFont = Plugin.Fonts.Body.Push();
    }

    public override void PostDraw()
    {
        bodyFont?.Dispose();
        bodyFont = null;
        ImGui.PopStyleVar(2);
        Theme.Pop();
    }

    private static FontAwesomeIcon IconFor(PoseType? t) => t switch
    {
        PoseType.Idle => FontAwesomeIcon.Male,
        PoseType.WeaponDrawn => FontAwesomeIcon.FistRaised,
        PoseType.Sit => FontAwesomeIcon.Chair,
        PoseType.GroundSit => FontAwesomeIcon.Couch,
        PoseType.Doze => FontAwesomeIcon.Bed,
        PoseType.Umbrella => FontAwesomeIcon.Umbrella,
        PoseType.Accessory => FontAwesomeIcon.Magic,
        null => FontAwesomeIcon.UserSlash,
        _ => FontAwesomeIcon.Crosshairs,
    };

    public override void Draw()
    {
        var p = plugin.Poses;
        var w = 210 * S;
        var dl = ImGui.GetWindowDrawList();

        // ---------- cabeçalho: tipo da pose + botões ----------
        var h = ImGui.GetFrameHeight();
        var start = ImGui.GetCursorScreenPos();
        var startX = ImGui.GetCursorPosX();
        var title = !p.InGame ? Loc.T("Fora do jogo") : p.Type is { } t ? PoseService.Label(t) : Loc.T("Sem variantes aqui");
        var c = start + new Vector2(h / 2, h / 2);
        var active = p.HasChoices;
        dl.AddCircleFilled(c, h / 2, (active ? Theme.Accent : Theme.TextMute).Alpha(0.16f).U32());
        Widgets.DrawIconCentered(dl, c, IconFor(p.InGame ? p.Type : null), active ? Theme.Accent : Theme.TextDim);
        ImGui.Dummy(new Vector2(h, h));
        ImGui.SameLine(0, 8 * S);
        ImGui.AlignTextToFramePadding();
        var textW = w - h - 8 * S - h * 2 - 8 * S;
        ImGui.TextColored(active ? Theme.Text : Theme.TextDim, Widgets.Ellipsize(title, textW));
        ImGui.SameLine(startX + w - h * 2 - 2 * S);
        if (Widgets.Button("cfg", FontAwesomeIcon.Cog, null, ButtonKind.Ghost, h, Loc.T("Configurações")))
            plugin.ToggleSettings();
        ImGui.SameLine(0, 2 * S);
        if (Widgets.Button("close", FontAwesomeIcon.Times, null, ButtonKind.Ghost, h, Loc.T("Fechar")))
            IsOpen = false;

        ImGui.Dummy(new Vector2(w, 2 * S));

        // ---------- sem nada para escolher ----------
        if (!active)
        {
            ImGui.PushTextWrapPos(startX + w);
            ImGui.TextColored(Theme.TextMute, p.InGame ? Loc.T("Sente, deite ou fique em pé para ver as poses.") : Loc.T("Entre com um personagem."));
            ImGui.PopTextWrapPos();
            return;
        }

        // ---------- lista de variantes ----------
        var type = p.Type!.Value;
        var rowH = 30 * S;
        var btn = rowH - 6 * S;
        for (var i = 0; i < p.Count; i++)
            DrawRow(p, type, i, w, rowH, btn);

        // ---------- andamento ----------
        if (p.Target != null)
        {
            ImGui.Dummy(new Vector2(0, 2 * S));
            var steps = Math.Max(1, p.StepsTotal);
            Widgets.Progress(Math.Min(1f, p.StepsDone / (float)steps), Theme.Accent, w, 4);
            ImGui.TextColored(Theme.TextDim, Loc.F("Trocando... {0}/{1}", Math.Min(p.StepsDone, steps), steps));
            var cw = Widgets.ButtonWidth(null, Loc.T("Cancelar"));
            ImGui.SameLine(startX + w - cw);
            if (Widgets.Button("cancel", null, Loc.T("Cancelar"), ButtonKind.Ghost)) p.Cancel();
        }
        else if (p.LastFailed)
        {
            ImGui.Dummy(new Vector2(0, 2 * S));
            ImGui.PushTextWrapPos(startX + w);
            ImGui.TextColored(Theme.Warning, Loc.T("Não deu para trocar a pose."));
            ImGui.PopTextWrapPos();
        }
    }

    private void DrawRow(PoseService p, PoseType type, int i, float w, float rowH, float btn)
    {
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        var current = i == p.Current;
        var going = p.Target == i;
        var busy = p.Target != null;

        // a linha toda é clicável; o botão à direita faz o mesmo
        var hitW = w - btn - 6 * S;
        var clicked = ImGui.InvisibleButton($"##row{i}", new Vector2(hitW, rowH));
        var hovered = ImGui.IsItemHovered();
        if (hovered && !current) Widgets.Tooltip(Loc.T("Usar esta pose"));

        var max = pos + new Vector2(w, rowH);
        var bg = current ? Theme.Accent.Alpha(0.18f) : going ? Theme.Accent.Alpha(0.09f) : hovered ? Theme.Surface2 : Theme.Surface;
        dl.AddRectFilled(pos, max, bg.U32(), 7 * S);
        if (current)
        {
            dl.AddRect(pos, max, Theme.Accent.Alpha(0.55f).U32(), 7 * S, 0, 1.2f * S);
            dl.AddRectFilled(pos + new Vector2(0, 7 * S), new Vector2(pos.X + 3 * S, max.Y - 7 * S), Theme.Accent.U32(), 2 * S);
        }

        // número
        var c = pos + new Vector2(17 * S, rowH / 2);
        dl.AddCircleFilled(c, 10 * S, (current ? Theme.Accent : Theme.Surface3).U32());
        var num = (i + 1).ToString();
        var ns = ImGui.CalcTextSize(num);
        dl.AddText(c - ns / 2, (current ? Theme.AccentText : Theme.TextDim).U32(), num);

        // nome
        var name = p.NameFor(type, i);
        var nameX = pos.X + 34 * S;
        var nameW = hitW - 34 * S - 4 * S;
        if (current)
        {
            var tag = Loc.T("atual");
            var ps = Widgets.PillSize(tag);
            if (nameW - ps.X - 6 * S > 30 * S)
            {
                nameW -= ps.X + 6 * S;
                Widgets.DrawPill(dl, new Vector2(pos.X + hitW - ps.X - 2 * S, pos.Y + (rowH - ps.Y) / 2), tag, Theme.Accent);
            }
        }
        dl.AddText(new Vector2(nameX, pos.Y + (rowH - ImGui.GetTextLineHeight()) / 2),
            (current ? Theme.Text : hovered ? Theme.Text : Theme.TextDim).U32(), Widgets.Ellipsize(name, nameW));

        // botão
        ImGui.SameLine(0, 6 * S);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4, 4) * S);
        ImGui.SetCursorScreenPos(new Vector2(pos.X + w - btn - 3 * S, pos.Y + (rowH - ImGui.GetFrameHeight()) / 2));
        var icon = current ? FontAwesomeIcon.Check : going ? FontAwesomeIcon.HourglassHalf : FontAwesomeIcon.Play;
        var kind = current ? ButtonKind.Primary : ButtonKind.Secondary;
        var pressed = Widgets.Button($"go{i}", icon, null, kind, btn,
            current ? Loc.T("Você já está nesta pose.") : Loc.T("Usar esta pose"), disabled: current || busy);
        ImGui.PopStyleVar();

        ImGui.SetCursorScreenPos(new Vector2(pos.X, max.Y + 3 * S));
        ImGui.Dummy(new Vector2(w, 0));

        if ((clicked || pressed) && !current && !busy)
            p.Request(i);
    }
}
