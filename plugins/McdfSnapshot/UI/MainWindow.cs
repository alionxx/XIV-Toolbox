using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace McdfSnapshot.UI;

internal sealed partial class MainWindow : Window
{
    private enum Page { Players, Analysis, Saved, Settings }

    private static readonly (Page Page, FontAwesomeIcon Icon, string Title, string Hint)[] Nav =
    {
        (Page.Players, FontAwesomeIcon.Users, "Jogadores", "Quem está perto de você"),
        (Page.Analysis, FontAwesomeIcon.Microscope, "Análise", "Mods de um jogador, por parte"),
        (Page.Saved, FontAwesomeIcon.FolderOpen, "Salvos", "Arquivos .mcdf e .pmp"),
        (Page.Settings, FontAwesomeIcon.Cog, "Configurações", "Pasta, nome e aparência"),
    };

    private readonly Plugin plugin;
    private readonly Configuration cfg;
    private readonly FileDialogManager fileDialog = new();
    private Page page = Page.Players;
    private string search = string.Empty;

    private static float S => Theme.Scale;

    public MainWindow(Plugin plugin)
        : base("Player Data###McdfSnapshotMain", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        cfg = plugin.Configuration;
        Size = new Vector2(900, 600);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(440, 360), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
        lastSig = Signature();
    }

    public void OpenSettings()
    {
        IsOpen = true;
        page = Page.Settings;
    }

    public void OpenAnalysis()
    {
        IsOpen = true;
        page = Page.Analysis;
    }

    // ---------- salvamento automático (1 s depois da última mudança) ----------
    private string lastSig;
    private DateTime lastChange;
    private bool dirty;

    private string Signature() =>
        $"{cfg.OutputFolder}|{cfg.FileNameTemplate}|{cfg.AskFileName}|{cfg.MaxDistance}|{cfg.OnlyFriends}|{cfg.OnlyParty}|{cfg.OnlyFreeCompany}|" +
        $"{cfg.OnlyModded}|{cfg.HideSelf}|{cfg.WorldFilter}|{cfg.SortMode}|{cfg.AccentColor}|{cfg.BackgroundColor}|{cfg.WindowOpacity}|{cfg.UiScale}|{cfg.SidebarMode}|{cfg.InstallAfterExport}|{cfg.ShowVanillaParts}";

    private void AutoSave()
    {
        var sig = Signature();
        if (sig != lastSig) { lastSig = sig; lastChange = DateTime.UtcNow; dirty = true; }
        if (dirty && DateTime.UtcNow - lastChange > TimeSpan.FromSeconds(1)) { try { cfg.Save(); } catch { } dirty = false; }
    }

    private IDisposable? bodyFont;

    public override void PreDraw()
    {
        Theme.Configure(cfg.AccentColor, cfg.BackgroundColor, cfg.WindowOpacity, cfg.UiScale);
        Plugin.Fonts.EnsureScale(cfg.UiScale);
        Theme.Push();
        bodyFont = Plugin.Fonts.Body.Push();
        Theme.PushTitleBar();
    }

    public override void PostDraw()
    {
        bodyFont?.Dispose();
        bodyFont = null;
        Theme.Pop();
    }

    public override void OnClose()
    {
        if (dirty) { try { cfg.Save(); } catch { } dirty = false; }
    }

    // ===================== componentes (iguais aos outros plugins) =====================
    private static void Tip(string text) { if (ImGui.IsItemHovered()) Widgets.Tooltip(text); }

    private static readonly Dictionary<string, float> CardHeights = new();

    private static void Card(string id, Action body, Vector4? accent = null)
    {
        var pad = new Vector2(18, 14) * S;
        var h = CardHeights.TryGetValue(id, out var known) ? known : 60 * S;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.Surface);
        ImGui.PushStyleColor(ImGuiCol.Border, Theme.BorderSoft);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 10 * S);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 1);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, pad);
        if (ImGui.BeginChild(id, new Vector2(-1, h), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (accent is { } a)
            {
                var p = ImGui.GetWindowPos(); var sz = ImGui.GetWindowSize();
                ImGui.GetWindowDrawList().AddRectFilled(p + new Vector2(0, 12 * S), new Vector2(p.X + 3 * S, p.Y + sz.Y - 12 * S), a.U32(), 2 * S);
            }
            body();
            CardHeights[id] = MathF.Max(24 * S, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + pad.Y);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(2);
        ImGui.Dummy(new Vector2(0, 2 * S));
    }

    private static void CardTitle(string title, string? sub = null)
    {
        Widgets.FontText(Plugin.Fonts.Title, title, Theme.Text);
        if (sub != null) { ImGui.PushTextWrapPos(0); ImGui.TextColored(Theme.TextMute, sub); ImGui.PopTextWrapPos(); }
        ImGui.Dummy(new Vector2(0, 2 * S));
    }

    private static void PageHeader(string title, string sub)
    {
        Widgets.FontText(Plugin.Fonts.Title, title, Theme.Text);
        ImGui.PushTextWrapPos(0); ImGui.TextColored(Theme.TextMute, sub); ImGui.PopTextWrapPos();
        ImGui.Dummy(new Vector2(0, 6 * S));
    }

    private static float Avail => ImGui.GetContentRegionAvail().X;

    private static bool Labeled(string label, float width, Func<string, bool> item, string? tip = null)
    {
        var avail = Avail;
        var lw = ImGui.CalcTextSize(label).X;
        var id = "##" + label;
        if (avail < width + lw + 14 * S)
        {
            ImGui.PushTextWrapPos(0); ImGui.TextColored(Theme.TextDim, label); ImGui.PopTextWrapPos();
            if (tip != null) Tip(tip);
            ImGui.SetNextItemWidth(Math.Min(width, avail));
            var c = item(id);
            if (tip != null) Tip(tip);
            return c;
        }
        ImGui.SetNextItemWidth(width);
        var changed = item(id);
        if (tip != null) Tip(tip);
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (tip != null) Tip(tip);
        return changed;
    }

    private static void SameLineIf(float nextWidth, float spacing = -1)
    {
        var sp = spacing < 0 ? ImGui.GetStyle().ItemSpacing.X : spacing;
        ImGui.SameLine(0, sp);
        if (ImGui.GetContentRegionAvail().X < nextWidth) ImGui.NewLine();
    }

    private static void Wrap(string text, Vector4 color)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }

    private static string FmtSize(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / 1024.0 / 1024 / 1024:0.0} GB"
        : bytes >= 1024 * 1024 ? $"{bytes / 1024.0 / 1024:0.0} MB"
        : $"{Math.Max(1, bytes / 1024)} KB";

    /// <summary>Botão-filtro: pill clicável que liga/desliga.</summary>
    private static bool Chip(string id, FontAwesomeIcon icon, string label, ref bool value, Vector4 color, string? tip = null)
    {
        var size = Widgets.PillSize(label, icon) + new Vector2(8, 8) * S;
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"##chip{id}", size);
        if (clicked) value = !value;
        var hovered = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        var bg = value ? color.Alpha(0.22f) : hovered ? Theme.Surface3 : Theme.Surface2;
        dl.AddRectFilled(pos, pos + size, bg.U32(), size.Y / 2);
        if (value) dl.AddRect(pos, pos + size, color.Alpha(0.7f).U32(), size.Y / 2, 0, 1.2f * S);
        var fg = value ? color : hovered ? Theme.Text : Theme.TextDim;
        var isz = Widgets.IconSize(icon);
        var x = pos.X + 12 * S;
        Widgets.DrawIcon(dl, new Vector2(x, pos.Y + (size.Y - isz.Y) / 2), icon, fg);
        dl.AddText(new Vector2(x + isz.X + 7 * S, pos.Y + (size.Y - ImGui.GetTextLineHeight()) / 2), fg.U32(), label);
        if (tip != null && hovered) Widgets.Tooltip(tip);
        return clicked;
    }

    private static float ChipWidth(FontAwesomeIcon icon, string label) => Widgets.PillSize(label, icon).X + 8 * S;

    // ===================== layout =====================
    private bool compactSidebar;

    public override void Draw()
    {
        using var content = Theme.Content();
        fileDialog.Draw();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * S);
        var avail = ImGui.GetContentRegionAvail();
        compactSidebar = cfg.SidebarMode == "compact" || (cfg.SidebarMode != "full" && avail.X < 760 * S);
        var sidebarW = (compactSidebar ? 64 : 240) * S;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, Theme.Sidebar);
        if (ImGui.BeginChild("##sidebar", new Vector2(sidebarW, avail.Y), false, ImGuiWindowFlags.NoScrollbar))
        {
            if (compactSidebar) DrawSidebarCompact(); else DrawSidebar();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        var dl = ImGui.GetWindowDrawList();
        var sbMax = ImGui.GetItemRectMax();
        dl.AddLine(new Vector2(sbMax.X, ImGui.GetItemRectMin().Y), sbMax, Theme.Border.U32());

        ImGui.SameLine(0, 0);
        var contentW = avail.X - sidebarW;
        if (ImGui.BeginChild("##content", new Vector2(contentW, avail.Y), false, ImGuiWindowFlags.NoScrollbar))
        {
            var pad = (contentW < 560 * S ? new Vector2(14, 12) : new Vector2(26, 22)) * S;
            ImGui.SetCursorPos(pad);
            if (ImGui.BeginChild("##contentInner", ImGui.GetContentRegionAvail() - new Vector2(pad.X, 6 * S), false))
            {
                switch (page)
                {
                    case Page.Analysis: DrawAnalysis(); break;
                    case Page.Saved: DrawSaved(); break;
                    case Page.Settings: DrawSettings(); break;
                    default: DrawPlayers(); break;
                }
            }
            ImGui.EndChild();
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        DrawNamePopup();
        AutoSave();
    }

    // ===================== barra lateral =====================
    private (string? Text, Vector4 Color) NavBadge(Page pg) =>
        pg == Page.Players && visibleCount > 0 ? (visibleCount.ToString(), Theme.TextDim)
        : pg == Page.Saved && savedFiles.Count > 0 ? (savedFiles.Count.ToString(), Theme.TextDim)
        : (null, Theme.TextDim);

    private void DrawSidebar()
    {
        var pad = 16 * S;
        var full = ImGui.GetContentRegionAvail();
        ImGui.SetCursorPos(new Vector2(pad, 20 * S));
        var innerW = full.X - pad * 2;

        var dl = ImGui.GetWindowDrawList();
        var p = ImGui.GetCursorScreenPos();
        var logo = 38 * S;
        dl.AddRectFilled(p, p + new Vector2(logo), Theme.Accent.U32(), 10 * S);
        dl.AddRectFilled(p, p + new Vector2(logo, logo / 2), Vector4.One.Alpha(0.12f).U32(), 10 * S);
        Widgets.DrawIconCentered(dl, p + new Vector2(logo / 2), FontAwesomeIcon.Camera, Theme.AccentText);
        var tx = p.X + logo + 12 * S;
        var textW = innerW - logo - 12 * S;
        float th;
        using (Plugin.Fonts.Heading.Push())
        {
            dl.AddText(new Vector2(tx, p.Y - 2 * S), Theme.Text.U32(), Widgets.Ellipsize("PLAYER DATA", textW));
            th = ImGui.GetTextLineHeight();
        }
        dl.AddText(new Vector2(tx, p.Y + th - 4 * S), Theme.TextMute.U32(), Widgets.Ellipsize("Visual de quem está perto", textW));
        ImGui.Dummy(new Vector2(innerW, logo));
        ImGui.Dummy(new Vector2(0, 14 * S));

        ImGui.SetCursorPosX(pad);
        Widgets.Overline("Navegação");
        foreach (var (pg, icon, title, hint) in Nav) DrawNav(pg, icon, title, hint, pad, innerW);

        var footerH = 128 * S;
        ImGui.SetCursorPos(new Vector2(pad, MathF.Max(ImGui.GetCursorPosY() + 8 * S, full.Y - footerH)));
        DrawStatusCard(innerW, footerH - 14 * S);
    }

    private void DrawNav(Page pg, FontAwesomeIcon icon, string title, string hint, float pad, float innerW)
    {
        var selected = page == pg;
        var dl = ImGui.GetWindowDrawList();
        ImGui.SetCursorPosX(pad - 6 * S);
        var pos = ImGui.GetCursorScreenPos();
        var w = innerW + 12 * S; var h = 50 * S;
        var max = pos + new Vector2(w, h);
        if (ImGui.InvisibleButton($"##nav{pg}", new Vector2(w, h))) page = pg;
        var hovered = ImGui.IsItemHovered();
        if (selected)
        {
            dl.AddRectFilled(pos, max, Theme.Surface2.U32(), 8 * S);
            dl.AddRectFilled(pos + new Vector2(0, 12 * S), new Vector2(pos.X + 3 * S, max.Y - 12 * S), Theme.Accent.U32(), 2 * S);
        }
        else if (hovered) dl.AddRectFilled(pos, max, Theme.Surface.U32(), 8 * S);

        var c = pos + new Vector2(26 * S, h / 2);
        dl.AddCircleFilled(c, 13 * S, (selected ? Theme.Accent : Theme.TextMute).Alpha(0.14f).U32());
        Widgets.DrawIconCentered(dl, c, icon, selected ? Theme.Accent : Theme.TextDim);

        var (badge, badgeCol) = NavBadge(pg);
        var badgeW = 0f;
        if (badge != null)
        {
            var ps = Widgets.PillSize(badge);
            badgeW = ps.X + 8 * S;
            Widgets.DrawPill(dl, new Vector2(max.X - 12 * S - ps.X, pos.Y + (h - ps.Y) / 2), badge, badgeCol);
        }
        var textW = w - 62 * S - badgeW;
        dl.AddText(new Vector2(pos.X + 50 * S, pos.Y + 8 * S), (selected ? Theme.Text : Theme.TextDim).U32(), Widgets.Ellipsize(title, textW));
        dl.AddText(new Vector2(pos.X + 50 * S, pos.Y + 27 * S), Theme.TextMute.U32(), Widgets.Ellipsize(hint, textW));
        ImGui.Dummy(new Vector2(0, 2 * S));
    }

    private void DrawSidebarCompact()
    {
        var full = ImGui.GetContentRegionAvail();
        var dl = ImGui.GetWindowDrawList();
        var size = 40 * S;
        var x = (full.X - size) / 2;

        ImGui.SetCursorPos(new Vector2(x, 18 * S));
        var p = ImGui.GetCursorScreenPos();
        dl.AddRectFilled(p, p + new Vector2(size), Theme.Accent.U32(), 10 * S);
        Widgets.DrawIconCentered(dl, p + new Vector2(size / 2), FontAwesomeIcon.Camera, Theme.AccentText);
        ImGui.Dummy(new Vector2(size));
        ImGui.Dummy(new Vector2(0, 10 * S));

        foreach (var (pg, icon, title, hint) in Nav)
        {
            ImGui.SetCursorPosX(x);
            var pos = ImGui.GetCursorScreenPos();
            var selected = page == pg;
            if (ImGui.InvisibleButton($"##cnav{pg}", new Vector2(size))) page = pg;
            var hovered = ImGui.IsItemHovered();
            if (hovered) Widgets.Tooltip($"{title}\n{hint}");
            if (selected || hovered)
                dl.AddRectFilled(pos, pos + new Vector2(size), (selected ? Theme.Surface2 : Theme.Surface).U32(), 8 * S);
            if (selected)
                dl.AddRectFilled(new Vector2(pos.X - x + 2 * S, pos.Y + 10 * S), new Vector2(pos.X - x + 5 * S, pos.Y + size - 10 * S), Theme.Accent.U32(), 2 * S);
            Widgets.DrawIconCentered(dl, pos + new Vector2(size / 2), icon, selected ? Theme.Accent : Theme.TextDim);
            ImGui.Dummy(new Vector2(0, 2 * S));
        }

        var (txt, col, sicon) = State();
        ImGui.SetCursorPosY(MathF.Max(ImGui.GetCursorPosY() + 8 * S, full.Y - size - 16 * S));
        ImGui.SetCursorPosX(x);
        var sp = ImGui.GetCursorScreenPos();
        dl.AddCircleFilled(sp + new Vector2(size / 2), 15 * S, col.Alpha(0.15f).U32());
        Widgets.DrawIconCentered(dl, sp + new Vector2(size / 2), sicon, col);
        ImGui.Dummy(new Vector2(size));
        if (ImGui.IsItemHovered()) Widgets.Tooltip(txt);
    }

    private (string, Vector4, FontAwesomeIcon) State()
    {
        var snap = plugin.Snapshotter;
        if (snap.Busy) return ("Salvando...", Theme.Info, FontAwesomeIcon.Save);
        if (plugin.Analyzer.Exporting) return ("Exportando mod...", Theme.Info, FontAwesomeIcon.FileExport);
        if (!plugin.Ipc.PenumbraAvailable) return ("Penumbra não carregado", Theme.Danger, FontAwesomeIcon.Times);
        if (!plugin.Ipc.GlamourerAvailable) return ("Glamourer não carregado", Theme.Warning, FontAwesomeIcon.ExclamationTriangle);
        return ("Pronto", Theme.Success, FontAwesomeIcon.Check);
    }

    private void DrawStatusCard(float w, float h)
    {
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        Widgets.DrawCard(dl, pos, pos + new Vector2(w, h));
        var (txt, col, icon) = State();

        var c = pos + new Vector2(24 * S, 28 * S);
        dl.AddCircleFilled(c, 14 * S, col.Alpha(0.15f).U32());
        Widgets.DrawIconCentered(dl, c, icon, col);
        var x = pos.X + 48 * S;
        var tw = w - 56 * S;
        dl.AddText(new Vector2(x, pos.Y + 10 * S), Theme.Text.U32(), Widgets.Ellipsize(txt, tw));
        dl.AddText(new Vector2(x, pos.Y + 29 * S), Theme.TextMute.U32(), Widgets.Ellipsize("plugins necessários", tw));

        var y = pos.Y + 56 * S;
        foreach (var (name, ok, required) in Deps())
        {
            var dc = ok ? Theme.Success : required ? Theme.Danger : Theme.TextMute;
            dl.AddCircleFilled(new Vector2(pos.X + 20 * S, y + ImGui.GetTextLineHeight() / 2), 4 * S, dc.U32());
            dl.AddText(new Vector2(pos.X + 32 * S, y), (ok ? Theme.TextDim : Theme.TextMute).U32(), name + (required ? "" : " (opcional)"));
            y += ImGui.GetTextLineHeight() + 2 * S;
        }
        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(new Vector2(w, h));
    }

    private (string Name, bool Ok, bool Required)[] Deps() =>
    [
        ("Penumbra", plugin.Ipc.PenumbraAvailable, true),
        ("Glamourer", plugin.Ipc.GlamourerAvailable, true),
        ("Customize+", plugin.Ipc.CustomizeAvailable, false),
    ];

    // ===================== Jogadores =====================
    private int visibleCount;

    private sealed record Row(IPlayerCharacter Player, string Name, string World, float Distance, bool Self,
                              bool Friend, bool Party, bool Fc, string FcTag, int? Mods);

    private List<Row> GatherPlayers(out List<string> worlds)
    {
        var me = Plugin.ObjectTable.LocalPlayer;
        var myWorld = me?.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty;
        var myTag = me?.CompanyTag.TextValue ?? string.Empty;
        var rows = new List<Row>();
        var worldSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in Plugin.ObjectTable.OfType<IPlayerCharacter>())
        {
            var dist = me == null ? 0f : Vector3.Distance(me.Position, p.Position);
            if (dist > cfg.MaxDistance) continue;
            var world = p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "?";
            worldSet.Add(world);
            var self = me != null && p.Address == me.Address;
            var flags = p.StatusFlags;
            var tag = p.CompanyTag.TextValue;
            var fc = !self && myTag.Length > 0 && tag == myTag && world == myWorld;
            rows.Add(new Row(p, p.Name.TextValue, world, dist, self,
                (flags & StatusFlags.Friend) != 0, (flags & (StatusFlags.PartyMember | StatusFlags.AllianceMember)) != 0,
                fc, tag, plugin.Scanner.Count(p.ObjectIndex, p.Address)));
        }
        worlds = worldSet.ToList();

        IEnumerable<Row> q = rows;
        if (cfg.HideSelf) q = q.Where(r => !r.Self);
        if (search.Length > 0)
            q = q.Where(r => r.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || r.World.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || (r.FcTag.Length > 0 && r.FcTag.Contains(search, StringComparison.OrdinalIgnoreCase)));
        // amigos / grupo / FC somam entre si ("qualquer um deles")
        if (cfg.OnlyFriends || cfg.OnlyParty || cfg.OnlyFreeCompany)
            q = q.Where(r => (cfg.OnlyFriends && r.Friend) || (cfg.OnlyParty && r.Party) || (cfg.OnlyFreeCompany && r.Fc));
        if (cfg.OnlyModded) q = q.Where(r => r.Mods is > 0);
        if (cfg.WorldFilter == "@mine") q = q.Where(r => r.World == myWorld);
        else if (cfg.WorldFilter.Length > 0) q = q.Where(r => r.World == cfg.WorldFilter);

        q = cfg.SortMode == "name"
            ? q.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            : q.OrderBy(r => r.Self ? -1 : r.Distance);
        return q.ToList();
    }

    private void DrawPlayers()
    {
        var rows = GatherPlayers(out var worlds);
        visibleCount = rows.Count;
        PageHeader("Jogadores", "Salvar guarda o visual de agora (.mcdf). A lupa mostra os mods dele por parte e deixa exportar como mod do Penumbra.");

        // ---- barra de busca + alvo ----
        var target = Plugin.TargetManager.Target as IPlayerCharacter;
        var busy = plugin.Snapshotter.Busy || !plugin.Ipc.PenumbraAvailable;
        var targetLabel = target == null ? "Salvar alvo" : $"Salvar alvo: {target.Name}";
        var tbw = Widgets.ButtonWidth(FontAwesomeIcon.Crosshairs, targetLabel);
        var searchW = MathF.Max(160 * S, Avail - tbw - 8 * S);
        if (Avail < 160 * S + tbw + 8 * S) searchW = Avail;
        Widgets.SearchBox("search", ref search, "Buscar por nome, mundo ou tag da FC", searchW);
        SameLineIf(tbw, 8 * S);
        if (Widgets.Button("target", FontAwesomeIcon.Crosshairs, targetLabel, ButtonKind.Primary, 0,
                target == null ? "Mire em um jogador para usar este botão. Também funciona com /playerdata salvar." : null,
                disabled: busy || target == null))
            plugin.Snapshot(target!);

        // ---- filtros ----
        ImGui.Dummy(new Vector2(0, 2 * S));
        bool f = cfg.OnlyFriends, pt = cfg.OnlyParty, fc = cfg.OnlyFreeCompany, md = cfg.OnlyModded, hs = cfg.HideSelf;
        if (Chip("friends", FontAwesomeIcon.UserFriends, "Amigos", ref f, Theme.Accent, "Só quem está na sua lista de amigos.")) cfg.OnlyFriends = f;
        SameLineIf(ChipWidth(FontAwesomeIcon.Users, "Grupo"), 6 * S);
        if (Chip("party", FontAwesomeIcon.Users, "Grupo", ref pt, Theme.Info, "Só quem está no seu grupo ou aliança.")) cfg.OnlyParty = pt;
        SameLineIf(ChipWidth(FontAwesomeIcon.Flag, "Minha FC"), 6 * S);
        if (Chip("fc", FontAwesomeIcon.Flag, "Minha FC", ref fc, Theme.Teal, "Só quem tem a mesma tag de Free Company que você (no mesmo mundo).")) cfg.OnlyFreeCompany = fc;
        SameLineIf(ChipWidth(FontAwesomeIcon.Magic, "Com mods"), 6 * S);
        if (Chip("mods", FontAwesomeIcon.Magic, "Com mods", ref md, Theme.Violet, "Só quem aparece para você com arquivos de mod do Penumbra.")) cfg.OnlyModded = md;
        SameLineIf(ChipWidth(FontAwesomeIcon.EyeSlash, "Esconder eu"), 6 * S);
        if (Chip("self", FontAwesomeIcon.EyeSlash, "Esconder eu", ref hs, Theme.TextDim)) cfg.HideSelf = hs;

        // mundo, distância, ordem
        var worldLabel = cfg.WorldFilter == "" ? "Todos os mundos" : cfg.WorldFilter == "@mine" ? "Meu mundo" : cfg.WorldFilter;
        SameLineIf(170 * S, 12 * S);
        ImGui.SetNextItemWidth(170 * S);
        using (var combo = ImRaii.Combo("##world", worldLabel))
        {
            if (combo)
            {
                if (ImGui.Selectable("Todos os mundos", cfg.WorldFilter == "")) cfg.WorldFilter = "";
                if (ImGui.Selectable("Meu mundo", cfg.WorldFilter == "@mine")) cfg.WorldFilter = "@mine";
                foreach (var w in worlds)
                    if (ImGui.Selectable(w, cfg.WorldFilter == w)) cfg.WorldFilter = w;
            }
        }
        SameLineIf(150 * S, 8 * S);
        var dist = cfg.MaxDistance;
        ImGui.SetNextItemWidth(150 * S);
        if (ImGui.SliderFloat("##dist", ref dist, 5f, 200f, "até %.0f y")) cfg.MaxDistance = dist;
        Tip("Distância máxima até você.");
        SameLineIf(ImGui.GetFrameHeight(), 8 * S);
        var byName = cfg.SortMode == "name";
        if (Widgets.Button("sort", byName ? FontAwesomeIcon.SortAlphaDown : FontAwesomeIcon.SortNumericDown, null, ButtonKind.Secondary, 0,
                byName ? "Ordem: nome (clique para distância)" : "Ordem: distância (clique para nome)"))
            cfg.SortMode = byName ? "dist" : "name";
        var anyFilter = f || pt || fc || md || hs || cfg.WorldFilter.Length > 0 || search.Length > 0;
        if (anyFilter)
        {
            SameLineIf(Widgets.ButtonWidth(FontAwesomeIcon.Times, "Limpar"), 8 * S);
            if (Widgets.Button("clear", FontAwesomeIcon.Times, "Limpar", ButtonKind.Ghost))
            {
                cfg.OnlyFriends = cfg.OnlyParty = cfg.OnlyFreeCompany = cfg.OnlyModded = cfg.HideSelf = false;
                cfg.WorldFilter = string.Empty;
                search = string.Empty;
            }
        }

        ImGui.Dummy(new Vector2(0, 2 * S));
        var resultH = plugin.Snapshotter.LastMessage.Length > 0 ? 64 * S + plugin.Snapshotter.LastWarnings.Count * ImGui.GetTextLineHeightWithSpacing() : 0;
        var listH = ImGui.GetContentRegionAvail().Y - resultH;

        if (rows.Count == 0)
        {
            Widgets.EmptyState(FontAwesomeIcon.UserSlash, "Ninguém por aqui",
                anyFilter ? "Nenhum jogador passa nos filtros." : "Não há jogadores dentro da distância escolhida.", listH);
        }
        else if (ImGui.BeginChild("##players", new Vector2(-1, listH), false))
        {
            if (ImGui.BeginTable("##pt", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX))
            {
                ImGui.TableSetupColumn("Jogador", ImGuiTableColumnFlags.WidthStretch, 3f);
                ImGui.TableSetupColumn("Mods", ImGuiTableColumnFlags.WidthFixed, 80 * S);
                ImGui.TableSetupColumn("Dist.", ImGuiTableColumnFlags.WidthFixed, 50 * S);
                ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, Widgets.ButtonWidth(FontAwesomeIcon.Camera, "Salvar") + ImGui.GetFrameHeight() + 10 * S);
                ImGui.TableHeadersRow();
                foreach (var r in rows) DrawPlayerRow(r, busy);
                ImGui.EndTable();
            }
        }
        if (rows.Count > 0) ImGui.EndChild();

        DrawLastResult();
    }

    private void DrawPlayerRow(Row r, bool busy)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(r.Self ? Theme.Accent : Theme.Text, r.Name);
        ImGui.SameLine(0, 6 * S);
        Widgets.Muted($"«{r.World}»");
        if (r.Self) { ImGui.SameLine(0, 6 * S); Widgets.Pill("você", Theme.Accent); }
        if (r.Friend) { ImGui.SameLine(0, 6 * S); Widgets.Pill("amigo", Theme.Accent, FontAwesomeIcon.UserFriends); }
        if (r.Party) { ImGui.SameLine(0, 6 * S); Widgets.Pill("grupo", Theme.Info, FontAwesomeIcon.Users); }
        if (r.FcTag.Length > 0) { ImGui.SameLine(0, 6 * S); Widgets.Pill($"«{r.FcTag}»", r.Fc ? Theme.Teal : Theme.TextMute); }

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        if (r.Mods is null) Widgets.Muted("...");
        else if (r.Mods == 0) Widgets.Muted("nenhum");
        else Widgets.Pill($"{r.Mods}", Theme.Violet, FontAwesomeIcon.Magic);
        if (r.Mods is > 0) Tip($"{r.Mods} arquivos de mod carregados agora.");

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        Widgets.Dim(r.Self ? "—" : $"{r.Distance:0} y");

        ImGui.TableNextColumn();
        if (Widgets.Button($"an{r.Player.ObjectIndex}", FontAwesomeIcon.Microscope, null, ButtonKind.Ghost, ImGui.GetFrameHeight(),
                "Analisar: ver os mods por parte (cabelo, corpo, roupa...) e exportar como mod do Penumbra.", !plugin.Ipc.PenumbraAvailable))
            plugin.Analyze(r.Player);
        ImGui.SameLine(0, 4 * S);
        if (Widgets.Button($"save{r.Player.ObjectIndex}", FontAwesomeIcon.Camera, "Salvar", ButtonKind.Secondary, 0, null, busy))
            plugin.Snapshot(r.Player);
    }

    private void DrawLastResult()
    {
        var snap = plugin.Snapshotter;
        if (snap.LastMessage.Length == 0) return;
        ImGui.Dummy(new Vector2(0, 2 * S));
        var color = snap.Busy ? Theme.Info : snap.LastFailed ? Theme.Danger : snap.LastWarnings.Count > 0 ? Theme.Warning : Theme.Success;
        Card("##last", () =>
        {
            var icon = snap.Busy ? FontAwesomeIcon.Save : snap.LastFailed ? FontAwesomeIcon.Times : snap.LastWarnings.Count > 0 ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.Check;
            Widgets.Icon(icon, color);
            ImGui.SameLine(0, 8 * S);
            ImGui.PushTextWrapPos(0);
            ImGui.TextColored(Theme.Text, snap.LastMessage);
            ImGui.PopTextWrapPos();
            foreach (var w in snap.LastWarnings.Take(6)) Wrap("• " + w, Theme.Warning);
            if (!snap.Busy && !snap.LastFailed && snap.LastPath != null && File.Exists(snap.LastPath))
            {
                if (Widgets.Button("showLast", FontAwesomeIcon.FolderOpen, "Mostrar na pasta", ButtonKind.Ghost)) ShowInExplorer(snap.LastPath);
            }
        }, color);
    }

    // ===================== janela do nome =====================
    private CharacterSnapshot? pendingSnap;
    private string pendingName = string.Empty;
    private bool openPopup;

    public void AskName(CharacterSnapshot snap)
    {
        pendingSnap = snap;
        pendingName = plugin.Snapshotter.FileNameFor(snap);
        openPopup = true;
    }

    private void DrawNamePopup()
    {
        const string id = "Salvar MCDF###mcdfName";
        if (openPopup) { ImGui.OpenPopup(id); openPopup = false; }
        if (pendingSnap is not { } snap) return;

        ImGui.SetNextWindowSize(new Vector2(480 * S, 0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(18, 16) * S);
        var open = true;
        if (ImGui.BeginPopupModal(id, ref open, ImGuiWindowFlags.NoResize | ImGuiWindowFlags.AlwaysAutoResize))
        {
            CardTitle($"{snap.Name} «{snap.World}»",
                $"Lido às {snap.Time:HH:mm:ss} · {snap.Files.Count} arquivos de mod" + (snap.GlamourerData.Length > 0 ? " · com Glamourer" : " · sem Glamourer") + (snap.CustomizePlusData.Length > 0 ? " · com C+" : string.Empty));
            foreach (var w in snap.Warnings) Wrap("• " + w, Theme.Warning);

            Widgets.Dim("Nome do arquivo");
            ImGui.SetNextItemWidth(-1);
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            var enter = ImGui.InputText("##fname", ref pendingName, 200, ImGuiInputTextFlags.EnterReturnsTrue);
            var path = plugin.Snapshotter.PathFor(pendingName);
            Widgets.Muted(Widgets.Ellipsize(path, ImGui.GetContentRegionAvail().X));
            Tip(path);
            var exists = File.Exists(path);
            if (exists) Wrap("Já existe um arquivo com esse nome: ele será substituído.", Theme.Warning);

            ImGui.Dummy(new Vector2(0, 4 * S));
            var rowX = ImGui.GetCursorPosX();
            var rowW = Avail;
            if (Widgets.Button("pReset", FontAwesomeIcon.Undo, "Nome padrão", ButtonKind.Ghost, 0, $"Modelo: {cfg.FileNameTemplate}"))
                pendingName = plugin.Snapshotter.FileNameFor(snap);
            var bw = Widgets.ButtonWidth(FontAwesomeIcon.Save, exists ? "Substituir" : "Salvar");
            var cw = Widgets.ButtonWidth(null, "Cancelar");
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX() + 8 * S, rowX + rowW - bw - cw - 8 * S));
            if (Widgets.Button("pCancel", null, "Cancelar", ButtonKind.Secondary))
            {
                pendingSnap = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine(0, 8 * S);
            if (Widgets.Button("pSave", FontAwesomeIcon.Save, exists ? "Substituir" : "Salvar", ButtonKind.Primary, 0, null, plugin.Snapshotter.Busy) || (enter && !plugin.Snapshotter.Busy))
            {
                plugin.Snapshotter.Save(snap, pendingName);
                pendingSnap = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
        else if (!open)
        {
            pendingSnap = null;
        }
        ImGui.PopStyleVar();
    }

    // ===================== Salvos =====================
    private List<FileInfo> savedFiles = [];
    private DateTime savedScan;
    private string? confirmDelete;

    private void RefreshSaved(bool force = false)
    {
        if (!force && DateTime.UtcNow - savedScan < TimeSpan.FromSeconds(3)) return;
        savedScan = DateTime.UtcNow;
        try
        {
            var dir = new DirectoryInfo(cfg.OutputFolder);
            var mods = new DirectoryInfo(Path.Combine(cfg.OutputFolder, "Mods"));
            savedFiles = (dir.Exists ? dir.GetFiles("*.mcdf") : [])
                .Concat(mods.Exists ? mods.GetFiles("*.pmp") : [])
                .OrderByDescending(f => f.LastWriteTime).ToList();
        }
        catch { savedFiles = []; }
    }

    private void DrawSaved()
    {
        RefreshSaved();
        PageHeader("Salvos", $"Snapshots (.mcdf) e mods exportados (.pmp, na subpasta Mods) em {cfg.OutputFolder}");
        if (Widgets.Button("openDir", FontAwesomeIcon.FolderOpen, "Abrir pasta", ButtonKind.Secondary)) OpenFolder();
        ImGui.SameLine(0, 8 * S);
        if (Widgets.Button("refresh", FontAwesomeIcon.Sync, "Atualizar", ButtonKind.Ghost)) RefreshSaved(true);
        if (savedFiles.Count > 0)
        {
            ImGui.SameLine(0, 12 * S);
            ImGui.AlignTextToFramePadding();
            Widgets.Muted($"{savedFiles.Count} arquivo(s) · {FmtSize(savedFiles.Sum(f => f.Length))}");
        }
        ImGui.Dummy(new Vector2(0, 2 * S));

        if (savedFiles.Count == 0)
        {
            Widgets.EmptyState(FontAwesomeIcon.FolderOpen, "Nada salvo ainda", "Os snapshots que você salvar aparecem aqui.");
            return;
        }

        if (!ImGui.BeginChild("##saved", ImGui.GetContentRegionAvail(), false)) { ImGui.EndChild(); return; }
        if (ImGui.BeginTable("##st", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX))
        {
            var h = ImGui.GetFrameHeight();
            ImGui.TableSetupColumn("Arquivo", ImGuiTableColumnFlags.WidthStretch, 3f);
            ImGui.TableSetupColumn("Tamanho", ImGuiTableColumnFlags.WidthFixed, 80 * S);
            ImGui.TableSetupColumn("Data", ImGuiTableColumnFlags.WidthFixed, 120 * S);
            ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthFixed, h * 3 + 12 * S);
            ImGui.TableHeadersRow();
            foreach (var file in savedFiles)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                var isPmp = file.Extension.Equals(".pmp", StringComparison.OrdinalIgnoreCase);
                Widgets.Pill(isPmp ? "mod" : "mcdf", isPmp ? Theme.Violet : Theme.Info);
                ImGui.SameLine(0, 8 * S);
                ImGui.TextUnformatted(Path.GetFileNameWithoutExtension(file.Name));
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                Widgets.Dim(FmtSize(file.Length));
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                Widgets.Dim(file.LastWriteTime.ToString("dd/MM/yyyy HH:mm"));
                ImGui.TableNextColumn();
                if (isPmp)
                {
                    if (Widgets.Button("inst" + file.Name, FontAwesomeIcon.Download, null, ButtonKind.Ghost, h, "Instalar no Penumbra", !plugin.Ipc.PenumbraAvailable))
                        plugin.Ipc.InstallMod(file.FullName);
                }
                else ImGui.Dummy(new Vector2(h));
                ImGui.SameLine(0, 4 * S);
                if (Widgets.Button("show" + file.Name, FontAwesomeIcon.Search, null, ButtonKind.Ghost, h, "Mostrar na pasta")) ShowInExplorer(file.FullName);
                ImGui.SameLine(0, 4 * S);
                var confirming = confirmDelete == file.FullName;
                if (Widgets.Button("del" + file.Name, confirming ? FontAwesomeIcon.Check : FontAwesomeIcon.Trash, null, ButtonKind.Danger, h,
                        confirming ? "Clique de novo para mandar para a lixeira." : "Mandar para a lixeira"))
                {
                    if (confirming)
                    {
                        try
                        {
                            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file.FullName,
                                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        }
                        catch (Exception ex) { Plugin.Log.Warning(ex, "Falha ao apagar"); }
                        confirmDelete = null;
                        RefreshSaved(true);
                    }
                    else confirmDelete = file.FullName;
                }
            }
            ImGui.EndTable();
        }
        ImGui.EndChild();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(cfg.OutputFolder);
            Process.Start(new ProcessStartInfo(cfg.OutputFolder) { UseShellExecute = true });
        }
        catch (Exception ex) { Plugin.Log.Warning(ex, "Falha ao abrir a pasta"); }
    }

    private static void ShowInExplorer(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { Plugin.Log.Warning(ex, "Falha ao abrir o Explorer"); }
    }

    // ===================== Configurações =====================
    private void DrawSettings()
    {
        PageHeader("Configurações", "Tudo é salvo automaticamente.");
        if (!ImGui.BeginChild("##set", ImGui.GetContentRegionAvail(), false)) { ImGui.EndChild(); return; }

        Card("##files", () =>
        {
            CardTitle("Arquivos", "Onde os .mcdf são salvos e como eles se chamam.");
            Widgets.Dim("Pasta");
            var folder = cfg.OutputFolder;
            var bw = Widgets.ButtonWidth(FontAwesomeIcon.FolderOpen, "Escolher");
            ImGui.SetNextItemWidth(MathF.Max(120 * S, Avail - bw - 8 * S));
            if (ImGui.InputText("##folder", ref folder, 512)) cfg.OutputFolder = folder;
            SameLineIf(bw, 8 * S);
            if (Widgets.Button("pick", FontAwesomeIcon.FolderOpen, "Escolher", ButtonKind.Secondary))
                fileDialog.OpenFolderDialog("Pasta dos MCDF", (ok, path) => { if (ok) cfg.OutputFolder = path; }, cfg.OutputFolder);

            ImGui.Dummy(new Vector2(0, 2 * S));
            Widgets.Dim("Nome padrão do arquivo");
            var tpl = cfg.FileNameTemplate;
            ImGui.SetNextItemWidth(MathF.Min(Avail, 360 * S));
            if (ImGui.InputText("##tpl", ref tpl, 200)) cfg.FileNameTemplate = tpl;
            Widgets.Muted("Marcadores: {nome} {mundo} {data} {hora}");
            var example = new CharacterSnapshot { Name = "Nome Sobrenome", World = "Mundo", Time = DateTime.Now };
            Widgets.Muted("Exemplo: " + plugin.Snapshotter.FileNameFor(example) + ".mcdf");

            ImGui.Dummy(new Vector2(0, 2 * S));
            var ask = cfg.AskFileName;
            if (Widgets.Toggle("ask", "Perguntar o nome antes de salvar", ref ask,
                    "Ligado: ao clicar em Salvar abre uma janela para editar o nome. Desligado: salva direto com o nome padrão.")) cfg.AskFileName = ask;
        });

        Card("##look", DrawAppearance, Theme.Accent);

        Card("##about", () =>
        {
            CardTitle("Comandos e dependências");
            foreach (var (cmd, what) in new[] { ("/playerdata  ou  /pdata", "abre ou fecha esta janela"), ("/playerdata salvar", "salva o MCDF do jogador na sua mira"), ("/playerdata analisar", "analisa os mods do jogador na sua mira") })
            {
                ImGui.TextUnformatted(cmd);
                if (Avail >= 150 * S + ImGui.CalcTextSize(what).X) { ImGui.SameLine(150 * S); Widgets.Muted(what); }
                else { ImGui.Indent(12 * S); Widgets.Muted(what); ImGui.Unindent(12 * S); }
            }
            ImGui.Dummy(new Vector2(0, 4 * S));
            foreach (var (name, ok, required) in Deps())
            {
                Widgets.Pill(ok ? "carregado" : "ausente", ok ? Theme.Success : required ? Theme.Danger : Theme.TextMute, ok ? FontAwesomeIcon.Check : FontAwesomeIcon.Times);
                ImGui.SameLine(0, 8 * S); ImGui.TextUnformatted(name); ImGui.SameLine(); Widgets.Muted(required ? "obrigatório" : "opcional");
            }
            ImGui.Dummy(new Vector2(0, 2 * S));
            Wrap("Animações e efeitos só entram no snapshot se estiverem carregados na hora (por exemplo, durante a emote).", Theme.TextMute);
        });
        ImGui.EndChild();
    }

    // ===================== Aparência (igual aos outros plugins) =====================
    private float? pendingScale;

    private static readonly (string Label, float Value)[] SizePresets = { ("Pequeno", 0.85f), ("Normal", 1f), ("Grande", 1.15f), ("Enorme", 1.3f) };
    private static readonly (string Mode, FontAwesomeIcon Icon, string Label)[] SidebarModes =
    {
        ("auto", FontAwesomeIcon.Magic, "Automática"), ("full", FontAwesomeIcon.Columns, "Completa"), ("compact", FontAwesomeIcon.Bars, "Só ícones"),
    };

    private void DrawAppearance()
    {
        CardTitle("Aparência", "Muda na hora e fica salvo.");
        Widgets.Dim("Cor de destaque");
        Swatches("acc", Theme.AccentPresets, cfg.AccentColor, c => cfg.AccentColor = c);
        CustomColor("accCustom", cfg.AccentColor, c => cfg.AccentColor = c);
        ImGui.Dummy(new Vector2(0, 2 * S));

        Widgets.Dim("Fundo");
        Swatches("bg", Theme.BackgroundPresets, cfg.BackgroundColor, c => cfg.BackgroundColor = c);
        CustomColor("bgCustom", cfg.BackgroundColor, c => cfg.BackgroundColor = c);
        ImGui.Dummy(new Vector2(0, 2 * S));

        var op = cfg.WindowOpacity * 100f;
        if (Labeled("Opacidade da janela (%)", 240 * S, id => ImGui.SliderFloat(id, ref op, 50, 100, "%.0f"),
                "Deixa o fundo da janela transparente para ver o jogo atrás.")) cfg.WindowOpacity = op / 100f;

        ImGui.Dummy(new Vector2(0, 2 * S));
        Widgets.Dim("Tamanho do texto e da interface");
        for (var i = 0; i < SizePresets.Length; i++)
        {
            var (label, value) = SizePresets[i];
            if (i > 0) SameLineIf(Widgets.ButtonWidth(null, label), 6 * S);
            var on = Math.Abs(cfg.UiScale - value) < 0.01f;
            if (Widgets.Button("sz" + label, null, label, on ? ButtonKind.Primary : ButtonKind.Secondary)) { cfg.UiScale = value; pendingScale = null; }
        }
        var pct = (pendingScale ?? cfg.UiScale) * 100f;
        Labeled("Ajuste fino (%)", 240 * S, id =>
        {
            var changed = ImGui.SliderFloat(id, ref pct, 70, 160, "%.0f%%");
            if (ImGui.IsItemActive()) pendingScale = pct / 100f;
            if (ImGui.IsItemDeactivated() && pendingScale.HasValue)
            {
                cfg.UiScale = MathF.Round(pendingScale.Value * 20f) / 20f;
                pendingScale = null;
            }
            return changed;
        }, "Arraste e solte: o tamanho muda quando você solta.");

        ImGui.Dummy(new Vector2(0, 2 * S));
        Widgets.Dim("Barra lateral");
        for (var i = 0; i < SidebarModes.Length; i++)
        {
            var (mode, icon, label) = SidebarModes[i];
            if (i > 0) SameLineIf(Widgets.ButtonWidth(icon, label), 6 * S);
            var on = cfg.SidebarMode == mode;
            if (Widgets.Button("sb" + mode, icon, label, on ? ButtonKind.Primary : ButtonKind.Secondary, 0,
                    mode == "auto" ? "Vira só ícones quando a janela fica estreita." : null)) cfg.SidebarMode = mode;
        }

        ImGui.Dummy(new Vector2(0, 4 * S));
        if (Widgets.Button("lookReset", FontAwesomeIcon.Undo, "Restaurar padrão", ButtonKind.Ghost))
        {
            var d = new Configuration();
            cfg.AccentColor = d.AccentColor; cfg.BackgroundColor = d.BackgroundColor;
            cfg.WindowOpacity = d.WindowOpacity; cfg.UiScale = d.UiScale; cfg.SidebarMode = d.SidebarMode;
            pendingScale = null;
        }
    }

    private static void Swatches(string id, (string Name, uint Rgb)[] presets, uint current, Action<uint> set)
    {
        var d = 24 * S;
        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < presets.Length; i++)
        {
            if (i > 0) SameLineIf(d, 8 * S);
            var pos = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton($"##{id}{i}", new Vector2(d))) set(presets[i].Rgb);
            var hovered = ImGui.IsItemHovered();
            if (hovered) Widgets.Tooltip(presets[i].Name);
            var c = pos + new Vector2(d / 2);
            dl.AddCircleFilled(c, d / 2 - 3 * S, Theme.Hex(presets[i].Rgb).U32());
            dl.AddCircle(c, d / 2 - 3 * S, Vector4.One.Alpha(0.15f).U32(), 0, 1);
            if (presets[i].Rgb == current) dl.AddCircle(c, d / 2, Theme.Text.U32(), 0, 2 * S);
            else if (hovered) dl.AddCircle(c, d / 2, Theme.TextMute.U32(), 0, 1.5f * S);
        }
    }

    private static void CustomColor(string id, uint current, Action<uint> set)
    {
        SameLineIf(24 * S + 70 * S, 12 * S);
        var v = Theme.Hex(current);
        var rgb = new Vector3(v.X, v.Y, v.Z);
        if (ImGui.ColorEdit3("##" + id, ref rgb, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoAlpha))
            set(Theme.ToRgb(new Vector4(rgb, 1)));
        Tip("Escolher outra cor");
        ImGui.SameLine(0, 6 * S); ImGui.AlignTextToFramePadding(); Widgets.Muted("outra");
    }
}
