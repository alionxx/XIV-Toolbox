using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using PoseType = FFXIVClientStructs.FFXIV.Client.Game.Control.EmoteController.PoseType;

namespace PosePicker.UI;

internal sealed class SettingsWindow : Window
{
    private readonly Plugin plugin;
    private readonly Configuration cfg;
    private IDisposable? bodyFont;
    private PoseType namesType = PoseType.GroundSit;

    private static float S => Theme.Scale;

    public SettingsWindow(Plugin plugin)
        : base("Pose Picker###PosePickerSettings", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        cfg = plugin.Configuration;
        Size = new Vector2(500, 620);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(380, 320), MaximumSize = new Vector2(float.MaxValue, float.MaxValue) };
        lastSig = Signature();
    }

    // ---------- salvamento automático (1 s depois da última mudança) ----------
    private string lastSig;
    private DateTime lastChange;
    private bool dirty;

    private string Signature() =>
        $"{cfg.Language}|{cfg.LockPosition}|{cfg.ShowStanding}|{cfg.HideWhenNothing}|{cfg.StepDelayMs}|" +
        $"{cfg.AccentColor}|{cfg.BackgroundColor}|{cfg.WindowOpacity}|{cfg.UiScale}|" +
        string.Join(",", cfg.PoseNames.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}"));

    private void AutoSave()
    {
        var sig = Signature();
        if (sig != lastSig) { lastSig = sig; lastChange = DateTime.UtcNow; dirty = true; }
        if (dirty && DateTime.UtcNow - lastChange > TimeSpan.FromSeconds(1)) { try { cfg.Save(); } catch { } dirty = false; }
    }

    public override void PreDraw()
    {
        Loc.Lang = cfg.Language;
        WindowName = Loc.T("Configurações") + " · Pose Picker###PosePickerSettings";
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

    public override void OnOpen()
    {
        if (plugin.Poses.Type is { } t) namesType = t;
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

    // ===================== página =====================
    public override void Draw()
    {
        using var content = Theme.Content();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * S);
        var pad = new Vector2(20, 16) * S;
        ImGui.SetCursorPos(ImGui.GetCursorPos() + pad);
        if (ImGui.BeginChild("##settingsInner", ImGui.GetContentRegionAvail() - new Vector2(pad.X, 6 * S), false))
        {
            Widgets.FontText(Plugin.Fonts.Title, Loc.T("Configurações"), Theme.Text);
            ImGui.TextColored(Theme.TextMute, Loc.T("Tudo é salvo automaticamente."));
            ImGui.Dummy(new Vector2(0, 6 * S));

            Card("##lang", DrawLanguage);
            Card("##window", DrawWindowOptions);
            Card("##names", DrawNames);
            Card("##look", DrawAppearance, Theme.Accent);
            Card("##cmds", DrawCommands);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        AutoSave();
    }

    private void DrawLanguage()
    {
        CardTitle(Loc.T("Idioma"));
        if (Widgets.Button("langEn", null, "English", cfg.Language == "en" ? ButtonKind.Primary : ButtonKind.Secondary)) cfg.Language = "en";
        SameLineIf(Widgets.ButtonWidth(null, "Português (Brasil)"), 6 * S);
        if (Widgets.Button("langPt", null, "Português (Brasil)", cfg.Language == "pt-BR" ? ButtonKind.Primary : ButtonKind.Secondary)) cfg.Language = "pt-BR";
    }

    private void DrawWindowOptions()
    {
        CardTitle(Loc.T("Janela"), Loc.T("Como a janela pequena se comporta."));
        var v = cfg.LockPosition;
        if (Widgets.Toggle("lock", Loc.T("Travar posição"), ref v, Loc.T("Impede que a janela seja arrastada sem querer."))) cfg.LockPosition = v;
        v = cfg.ShowStanding;
        if (Widgets.Toggle("standing", Loc.T("Mostrar poses em pé e com arma"), ref v, Loc.T("Desligado: a lista só aparece sentado ou deitado."))) cfg.ShowStanding = v;
        v = cfg.HideWhenNothing;
        if (Widgets.Toggle("hide", Loc.T("Esconder quando não houver o que escolher"), ref v,
                Loc.T("A janela some sozinha e volta quando houver variantes. Use /poses config para abrir estas configurações."))) cfg.HideWhenNothing = v;

        ImGui.Dummy(new Vector2(0, 2 * S));
        var delay = cfg.StepDelayMs;
        if (Labeled(Loc.T("Intervalo entre trocas (ms)"), 200 * S, id => ImGui.SliderInt(id, ref delay, 200, 1500),
                Loc.T("Para chegar numa pose o plugin usa /cpose quantas vezes for preciso. Aumente se alguma troca for ignorada.")))
            cfg.StepDelayMs = delay;
    }

    private void DrawNames()
    {
        CardTitle(Loc.T("Nomes das poses"), Loc.T("Dê um nome a cada variante (por exemplo, o mod que precisa dela)."));
        var counts = plugin.Poses.Counts;

        // segue a pose em que você está, até você escolher outra aqui
        ImGui.SetNextItemWidth(MathF.Min(Avail, 240 * S));
        using (var combo = ImRaii.Combo("##namesType", PoseService.Label(namesType)))
        {
            if (combo)
            {
                foreach (var t in Enum.GetValues<PoseType>())
                {
                    if ((int)t < counts.Length && counts[(int)t] is > 0 and < 2) continue;
                    if (ImGui.Selectable(PoseService.Label(t), t == namesType)) namesType = t;
                }
            }
        }
        Tip(Loc.T("Tipo"));

        var n = (int)namesType < counts.Length ? counts[(int)namesType] : 0;
        if (n <= 0)
        {
            ImGui.PushTextWrapPos(0); ImGui.TextColored(Theme.TextMute, Loc.T("Entre no jogo para ver quantas poses cada tipo tem.")); ImGui.PopTextWrapPos();
            return;
        }

        var key = PoseService.TypeKey(namesType);
        for (var i = 0; i < n; i++)
        {
            var k = $"{key}:{i}";
            var value = cfg.PoseNames.TryGetValue(k, out var s) ? s : string.Empty;
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.TextDim, $"{i + 1}");
            ImGui.SameLine(28 * S);
            ImGui.SetNextItemWidth(MathF.Min(Avail, 300 * S));
            if (ImGui.InputTextWithHint($"##pn{k}", Loc.F("Pose {0}", i + 1), ref value, 64))
            {
                if (string.IsNullOrWhiteSpace(value)) cfg.PoseNames.Remove(k);
                else cfg.PoseNames[k] = value;
            }
        }
    }

    private void DrawCommands()
    {
        CardTitle(Loc.T("Comandos"));
        foreach (var (cmd, what) in new[]
                 {
                     ("/poses", Loc.T("abre ou fecha a janela")),
                     ("/poses 2", Loc.T("vai para a pose 2 do tipo atual")),
                     ("/poses config", Loc.T("abre as configurações")),
                 })
        {
            ImGui.TextUnformatted(cmd);
            if (Avail >= 130 * S + ImGui.CalcTextSize(what).X) { ImGui.SameLine(130 * S); Widgets.Muted(what); }
            else { ImGui.Indent(12 * S); Widgets.Muted(what); ImGui.Unindent(12 * S); }
        }
    }

    // ===================== Aparência (igual aos outros plugins) =====================
    private float? pendingScale;

    private static readonly (string Label, float Value)[] SizePresets = { ("Pequeno", 0.85f), ("Normal", 1f), ("Grande", 1.15f), ("Enorme", 1.3f) };

    private void DrawAppearance()
    {
        CardTitle(Loc.T("Aparência"), Loc.T("Muda na hora e fica salvo."));
        Widgets.Dim(Loc.T("Cor de destaque"));
        Swatches("acc", Theme.AccentPresets, cfg.AccentColor, c => cfg.AccentColor = c);
        CustomColor("accCustom", cfg.AccentColor, c => cfg.AccentColor = c);
        ImGui.Dummy(new Vector2(0, 2 * S));

        Widgets.Dim(Loc.T("Fundo"));
        Swatches("bg", Theme.BackgroundPresets, cfg.BackgroundColor, c => cfg.BackgroundColor = c);
        CustomColor("bgCustom", cfg.BackgroundColor, c => cfg.BackgroundColor = c);
        ImGui.Dummy(new Vector2(0, 2 * S));

        var op = cfg.WindowOpacity * 100f;
        if (Labeled(Loc.T("Opacidade da janela (%)"), 200 * S, id => ImGui.SliderFloat(id, ref op, 50, 100, "%.0f"),
                Loc.T("Deixa o fundo da janela transparente para ver o jogo atrás."))) cfg.WindowOpacity = op / 100f;

        ImGui.Dummy(new Vector2(0, 2 * S));
        Widgets.Dim(Loc.T("Tamanho do texto e da interface"));
        for (var i = 0; i < SizePresets.Length; i++)
        {
            var (label, value) = SizePresets[i];
            var text = Loc.T(label);
            if (i > 0) SameLineIf(Widgets.ButtonWidth(null, text), 6 * S);
            var on = Math.Abs(cfg.UiScale - value) < 0.01f;
            if (Widgets.Button("sz" + label, null, text, on ? ButtonKind.Primary : ButtonKind.Secondary)) { cfg.UiScale = value; pendingScale = null; }
        }
        var pct = (pendingScale ?? cfg.UiScale) * 100f;
        Labeled(Loc.T("Ajuste fino (%)"), 200 * S, id =>
        {
            var changed = ImGui.SliderFloat(id, ref pct, 70, 160, "%.0f%%");
            if (ImGui.IsItemActive()) pendingScale = pct / 100f;
            if (ImGui.IsItemDeactivated() && pendingScale.HasValue)
            {
                cfg.UiScale = MathF.Round(pendingScale.Value * 20f) / 20f;
                pendingScale = null;
            }
            return changed;
        }, Loc.T("Arraste e solte: o tamanho muda quando você solta."));

        ImGui.Dummy(new Vector2(0, 4 * S));
        if (Widgets.Button("lookReset", FontAwesomeIcon.Undo, Loc.T("Restaurar padrão"), ButtonKind.Ghost))
        {
            var d = new Configuration();
            cfg.AccentColor = d.AccentColor; cfg.BackgroundColor = d.BackgroundColor;
            cfg.WindowOpacity = d.WindowOpacity; cfg.UiScale = d.UiScale;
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
            if (hovered) Widgets.Tooltip(Loc.T(presets[i].Name));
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
        Tip(Loc.T("Escolher outra cor"));
        ImGui.SameLine(0, 6 * S); ImGui.AlignTextToFramePadding(); Widgets.Muted(Loc.T("outra"));
    }
}
