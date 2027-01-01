using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;

namespace FightLog.UI;

/// <summary>Janelinha da luta em andamento: nome, HP e blocks. Abre quando uma luta começa; fechar vale até a próxima.</summary>
public sealed class MiniWindow : Window
{
    /// <summary>O que aparece de uma luta, refeito no máximo dez vezes por segundo.</summary>
    sealed class Shown
    {
        public Fight? Fight;
        public FightResult Result = new();
        public List<string> Lines = new();
        public DateTime Until;
        public readonly Specials.Target?[] Last = new Specials.Target?[2];
        public readonly LimitGauge[] Lb = { new(), new() };
        public readonly LimitSound Sound = new();
    }

    readonly Session session;
    readonly Shown told = new(), mine = new();
    Fight? seenTold, seenMine;
    IDisposable? font;

    static float S => Theme.Scale;
    static float Width => 284 * S;

    public MiniWindow(Session session) : base("Fight Log###FightLogMini",
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        this.session = session;
        RespectCloseHotkey = false;   // Esc no jogo não fecha
        DisableWindowSounds = true;
        session.ToggleMini = () => IsOpen = !IsOpen;
    }

    /// <summary>Roda mesmo com a janela fechada: abre em uma luta nova e fecha quando não há nenhuma.</summary>
    public override void PreOpenCheck()
    {
        var started = New(session.Store.Announcing, ref seenTold) | New(session.Store.Recorder, ref seenMine);
        if (started && Plugin.Cfg.MiniWindow) IsOpen = true;
        if (session.Store.Announcing == null && session.Store.Recorder == null) IsOpen = false;
        Sounds();
    }

    /// <summary>Toca mesmo com a janelinha fechada. Duas lutas ao mesmo tempo não dobram o som.</summary>
    void Sounds()
    {
        var (block, full) = (false, false);
        foreach (var (rec, s) in new[] { (session.Store.Announcing, told), (session.Store.Recorder, mine) })
        {
            if (rec == null) continue;
            if (s.Fight != rec.Fight || DateTime.UtcNow >= s.Until) Refresh(s, rec.Fight);
            var now = s.Sound.Follow(rec.Fight, s.Result);
            block |= now.Block;
            full |= now.Full;
        }
        // acompanha sempre, para não tocar atrasado ao ligar a opção
        if ((block || full) && Plugin.Cfg.LimitSounds) told.Sound.Start(full);
        told.Sound.Tick();
    }

    // uma luta que voltou pausada, ao abrir o jogo, só conta quando continuar
    static bool New(Recorder? rec, ref Fight? seen)
    {
        if (rec == null) { seen = null; return false; }
        if (rec.Paused || rec.Fight == seen) return false;
        seen = rec.Fight;
        return true;
    }

    public override void PreDraw()
    {
        font = Plugin.PushStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 9) * S);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar();
        font?.Dispose();
        font = null;
        Theme.Pop();
    }

    public override void Draw()
    {
        using var style = Plugin.PushContent();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 6) * S);
        var first = true;
        if (session.Store.Announcing is { } a) { One(a, told, true, first); first = false; }
        if (session.Store.Recorder is { } r) One(r, mine, false, first);
        ImGui.PopStyleVar();
    }

    void One(Recorder rec, Shown s, bool announcing, bool first)
    {
        ImGui.PushID(announcing ? 1 : 2);
        var f = rec.Fight;
        if (s.Fight != f || DateTime.UtcNow >= s.Until) Refresh(s, f);
        if (!first) { ImGui.Dummy(new Vector2(Width, 2 * S)); ImGui.Separator(); }
        Header(rec, announcing, first);
        Fighter(s, Side.Me, f.Me, s.Result.MyHp, Charts.Mine);
        Fighter(s, Side.Opponent, f.Opponent, s.Result.OppHp, Charts.Theirs);
        if (announcing || f.Announced == true)
        {
            var text = AnnouncePage.Score(f, s.Result);
            var done = AnnouncePage.Copied == text;
            if (Widgets.Button("copy", null, done ? T("Copied", "Copiado") : T("Copy the score", "Copiar o placar"), done ? ButtonKind.Secondary : ButtonKind.Primary, Width)) AnnouncePage.Copy(text);
            for (var i = 0; i < s.Lines.Count; i++) Phrase(i, s.Lines[i]);
        }
        ImGui.PopID();
    }

    static void Refresh(Shown s, Fight f)
    {
        s.Fight = f;
        s.Result = Engine.Compute(f);
        s.Lines = Announcer.Lines(f, s.Result);
        s.Until = DateTime.UtcNow.AddSeconds(0.1);
        foreach (var side in new[] { Side.Me, Side.Opponent })
            s.Last[(int)side] = f.Rules.Use == SpecialUse.Toggle ? Specials.Last(f, s.Result, side) : null;
    }

    /// <summary>Uma frase do momento: clicar copia. Quebra a linha em vez de cortar.</summary>
    static void Phrase(int i, string text)
    {
        var pad = new Vector2(10, 5) * S;
        var icon = 24 * S;
        var wrap = Width - pad.X - icon;
        var size = new Vector2(Width, ImGui.CalcTextSize(text, false, wrap).Y + pad.Y * 2);
        var p = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("##line" + i, size)) AnnouncePage.Copy(text);
        var hovered = ImGui.IsItemHovered();
        var done = AnnouncePage.Copied == text;
        var dl = ImGui.GetWindowDrawList();
        dl.AddRectFilled(p, p + size, (hovered ? Theme.Surface3 : Theme.Surface2).U32(), 6 * S);
        dl.AddText(ImGui.GetFont(), ImGui.GetFontSize(), p + pad, Theme.Text.U32(), text, wrap);
        Widgets.DrawIconCentered(dl, p + new Vector2(size.X - icon / 2, size.Y / 2), done ? FontAwesomeIcon.Check : FontAwesomeIcon.Copy, done ? Theme.Success : hovered ? Theme.Accent : Theme.TextMute);
        if (hovered) Widgets.Tooltip(done ? T("Copied", "Copiado") : T("Click to copy", "Clique para copiar"));
    }

    void Header(Recorder rec, bool announcing, bool first)
    {
        var p = ImGui.GetCursorScreenPos();
        var line = ImGui.GetTextLineHeight();
        var dl = ImGui.GetWindowDrawList();
        var x = line + 4 * S;
        var (text, color) = rec.Paused ? (T("Paused", "Pausado"), Theme.Warning) : (announcing ? T("Announcer", "Narrador") : rec.Fight.Rules.Name, Theme.TextMute);
        dl.AddText(p, color.U32(), Widgets.Ellipsize(text, Width - x));
        ImGui.Dummy(new Vector2(Width, line));
        if (!first) return;
        var after = ImGui.GetCursorScreenPos();
        var q = p + new Vector2(Width - line, 0);
        ImGui.SetCursorScreenPos(q - new Vector2(4, 4) * S);
        if (ImGui.InvisibleButton("##close", new Vector2(line) + new Vector2(8, 8) * S)) IsOpen = false;
        var hovered = ImGui.IsItemHovered();
        Widgets.DrawIconCentered(dl, q + new Vector2(line / 2), FontAwesomeIcon.Times, hovered ? Theme.Text : Theme.TextMute);
        if (hovered) Widgets.Tooltip(T("Close until the next fight", "Fechar até a próxima luta"));
        ImGui.SetCursorScreenPos(after);
    }

    void Fighter(Shown s, Side side, string name, int hp, Vector4 color)
    {
        var (f, r) = (s.Fight!, s.Result);
        var p = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var line = ImGui.GetTextLineHeight();
        var frac = f.Rules.Hp > 0 ? (float)hp / f.Rules.Hp : 0;
        var num = hp.ToString();
        var size = Widgets.FontTextSize(Plugin.Fonts.Title, num);
        dl.AddText(p + new Vector2(0, (size.Y - line) / 2), Theme.Text.U32(), Widgets.Ellipsize(name, Width - size.X - 10 * S));
        using (Plugin.Fonts.Title.Push()) dl.AddText(p + new Vector2(Width - size.X, 0), (frac > 0.2f ? Theme.Text : Theme.Danger).U32(), num);
        Widgets.DrawProgress(dl, p + new Vector2(0, size.Y + 2 * S), new Vector2(Width, 6 * S), frac, color);
        var y = size.Y + 12 * S;
        ImGui.Dummy(new Vector2(Width, y - 4 * S));
        var rules = f.Rules;
        if (rules.DefensesForSpecial > 0 || rules.HpBelow > 0 || rules.DefendingSpecialGives) Gauge(s, side);
        ImGui.Dummy(new Vector2(Width, 1 * S));
    }

    /// <summary>
    /// Linha do limit break: o medidor, os blocks e, à direita, o especial.
    /// Nas regras em que se escolhe, a linha toda vira botão depois do roll: "25 foi especial?".
    /// </summary>
    void Gauge(Shown s, Side side)
    {
        var (f, r) = (s.Fight!, s.Result);
        var (stored, defs) = side == Side.Me ? (r.MyStored, r.MyDefenses) : (r.OppStored, r.OppDefenses);
        var last = s.Last[(int)side];
        var can = last is { Can: true };
        var on = last is { On: true };
        var line = ImGui.GetTextLineHeight();
        var p = ImGui.GetCursorScreenPos();
        var size = new Vector2(Width, line + 6 * S);
        var dl = ImGui.GetWindowDrawList();
        var mid = p.Y + size.Y / 2;

        var clicked = can && ImGui.InvisibleButton("##lb" + side, size);
        var hovered = can && ImGui.IsItemHovered();
        if (!can) ImGui.Dummy(size);

        var max = f.Rules.DefensesForSpecial;
        var full = stored > 0;
        var (total, h) = (78 * S, 9 * S);
        s.Lb[(int)side].Draw(dl, new Vector2(p.X, mid - h / 2), new Vector2(total, h), f, stored, defs);
        var x = total + 9 * S;
        if (max > 0)
        {
            var n = Announcer.Blocks(f, r, side);
            dl.AddText(new Vector2(p.X + x, mid - line / 2), Theme.TextDim.U32(), n == 1 ? "1 block" : $"{n} blocks");
        }

        // à direita: o que dá para marcar, ou só o aviso de que está pronto
        var text = on ? T($"{last!.Value.Roll} was special", $"{last.Value.Roll} foi especial")
            : can ? T($"{last!.Value.Roll} was special?", $"{last.Value.Roll} foi especial?")
            : stored > 1 ? T($"{stored} LB ready", $"{stored} LB prontos") : full ? T("LB ready", "LB pronto") : "";
        if (text == "") return;
        var tw = ImGui.CalcTextSize(text).X;
        if (!can) { dl.AddText(new Vector2(p.X + Width - tw, mid - line / 2), LimitGauge.Edge.U32(), text); return; }
        var box = new Vector2(tw + 16 * S, size.Y);
        var q = new Vector2(p.X + Width - box.X, p.Y);
        if (on) dl.AddRectFilled(q, q + box, (hovered ? LimitGauge.Edge.Mix(Vector4.One, 0.14f) : LimitGauge.Edge).U32(), 5 * S);
        else
        {
            if (hovered) dl.AddRectFilled(q, q + box, LimitGauge.Edge.Alpha(0.18f).U32(), 5 * S);
            dl.AddRect(q, q + box, LimitGauge.Edge.Alpha(hovered ? 1 : 0.55f).U32(), 5 * S);
        }
        dl.AddText(q + new Vector2(8 * S, (size.Y - line) / 2), (on ? Theme.Hex(0x2A1A05) : LimitGauge.Edge).U32(), text);
        if (hovered) Widgets.Tooltip(on ? T("Click to remove the special from this attack.", "Clique para tirar o especial deste ataque.")
            : T($"Click if the {last!.Value.Roll} was a special (+{f.Rules.Bonus}).", $"Clique se o {last.Value.Roll} foi especial (+{f.Rules.Bonus})."));
        if (!clicked) return;
        Specials.Set(f, last!.Value.Turn, side, !on);
        session.Store.Changed();
        s.Until = default;
    }
}
