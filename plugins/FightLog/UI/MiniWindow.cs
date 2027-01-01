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
        public DateTime Until;
        public readonly Specials.Target?[] Last = new Specials.Target?[2], Next = new Specials.Target?[2];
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
        if (announcing)
        {
            var text = AnnouncePage.Score(f, s.Result);
            var done = AnnouncePage.Copied == text;
            if (Widgets.Button("copy", null, done ? T("Copied", "Copiado") : T("Copy the score", "Copiar o placar"), done ? ButtonKind.Secondary : ButtonKind.Primary, Width)) AnnouncePage.Copy(text);
        }
        ImGui.PopID();
    }

    static void Refresh(Shown s, Fight f)
    {
        s.Fight = f;
        s.Result = Engine.Compute(f);
        s.Until = DateTime.UtcNow.AddSeconds(0.1);
        var manual = f.Rules.Use == SpecialUse.Toggle;
        foreach (var side in new[] { Side.Me, Side.Opponent })
        {
            s.Last[(int)side] = manual ? Specials.Last(f, s.Result, side) : null;
            s.Next[(int)side] = manual ? Specials.Next(f, s.Result, side) : null;
        }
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
        var stored = side == Side.Me ? r.MyStored : r.OppStored;
        var counts = f.Rules.DefensesForSpecial > 0;
        if (counts)
        {
            var n = Announcer.Blocks(f, r, side);
            dl.AddText(p + new Vector2(0, y), Theme.TextDim.U32(), n == 1 ? "1 block" : $"{n} blocks");
        }
        if (stored > 0)
        {
            var text = stored == 1 ? T("Special ready", "Especial pronto") : T($"{stored} specials", $"{stored} especiais");
            dl.AddText(p + new Vector2(Width - ImGui.CalcTextSize(text).X, y), Theme.Accent.U32(), text);
        }
        ImGui.Dummy(new Vector2(Width, y + line));
        if (f.Rules.Use == SpecialUse.Toggle) SpecialButtons(s, side);
        ImGui.Dummy(new Vector2(Width, 1 * S));
    }

    /// <summary>Marca o especial deste lado: no último ataque, que já saiu, ou no próximo.</summary>
    void SpecialButtons(Shown s, Side side)
    {
        var gap = 6 * S;
        var w = (Width - gap) / 2;
        var last = s.Last[(int)side];
        var next = s.Next[(int)side];
        ImGui.PushID((int)side);
        Mark(s, side, last, "last", last is { } l ? T($"Was special ({l.Roll})", $"Foi especial ({l.Roll})") : T("Was special", "Foi especial"), w,
            T("The attack already rolled was a special", "O ataque que já saiu foi especial"), last == null ? T("No attack yet.", "Ainda não atacou.") : T("There was no special stored for that attack.", "Não havia especial guardado nesse ataque."));
        ImGui.SameLine(0, gap);
        Mark(s, side, next, "next", T("Will be special", "Vai ser especial"), w,
            T("The next attack will be a special", "O próximo ataque vai ser especial"), T("No special stored.", "Nenhum especial guardado."));
        ImGui.PopID();
    }

    void Mark(Shown s, Side side, Specials.Target? target, string id, string label, float w, string what, string why)
    {
        var can = target is { Can: true };
        var on = target is { On: true };
        var tip = can ? $"{what} (+{s.Fight!.Rules.Bonus}). {(on ? T("Click to remove.", "Clique para tirar.") : T("Click to mark.", "Clique para marcar."))}" : why;
        if (!Widgets.Button(id, null, label, on ? ButtonKind.Primary : ButtonKind.Secondary, w, tip, !can, height: ImGui.GetTextLineHeight() + 8 * S)) return;
        Specials.Set(s.Fight!, target!.Value.Turn, side, !on);
        session.Store.Changed();
        s.Until = default;
    }
}
