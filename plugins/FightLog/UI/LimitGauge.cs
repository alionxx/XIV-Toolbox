using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace FightLog.UI;

/// <summary>
/// Medidor de limit break: um pedaço por block, cheio quando há especial guardado. As cores são as do jogo, não as do tema.
/// Quando um block entra, a barra corre até encher e solta um brilho; quando fecha o especial, o brilho passa por ela toda.
/// </summary>
internal sealed class LimitGauge
{
    public static readonly Vector4 Edge = Theme.Hex(0xFFB938);
    static readonly Vector4 Core = Theme.Hex(0x7A4716);
    static readonly Vector4 CoreFull = Theme.Hex(0xB36A1C);
    static readonly Vector4 Shine = Theme.Hex(0xFFF3CF);

    public const float FillTime = 0.28f;
    const float FlashTime = 0.55f, BurstTime = 0.8f;
    const int MaxParts = 8;

    Fight? fight;
    int stored, defs, parts;
    float from, to;
    double at = -9, seen = -9, burst = -9;
    readonly double[] flash = new double[MaxParts];

    public static int Parts(Rules r) => r.DefensesForSpecial is > 1 and <= MaxParts ? r.DefensesForSpecial : 1;

    /// <summary>Compara com o que mostrava antes e, se algo entrou, começa a animação.</summary>
    void Follow(Fight f, int nowStored, int nowDefs, double time)
    {
        var n = Parts(f.Rules);
        var max = f.Rules.DefensesForSpecial;
        var goal = nowStored > 0 ? n : max > 0 ? Math.Clamp((float)nowDefs / max * n, 0, n) : 0;
        // outra luta, outras regras ou a janelinha acabou de abrir: mostra direto
        if (f != fight || n != parts || time - seen > 0.5)
        {
            (fight, parts, stored, defs, from, to) = (f, n, nowStored, nowDefs, goal, goal);
            at = burst = -9;
            Array.Fill(flash, -9);
        }
        seen = time;
        if (nowStored == stored && nowDefs == defs) return;

        var old = Shown(time);
        // fechou um especial; com o limite já guardado, as defesas só voltam ao começo
        var ready = nowStored > stored || (nowStored == stored && nowStored > 0 && nowDefs < defs);
        if (goal > old)
            for (var i = (int)old; i < (int)goal; i++) flash[i] = time + FillTime * (i + 1 - old) / (goal - old);
        else if (nowDefs > defs && nowStored > 0) flash[Math.Clamp((int)((float)nowDefs / max * n) - 1, 0, n - 1)] = time;   // já cheio: o pedaço deste block pisca
        if (ready) burst = time + (goal > old ? FillTime : 0);
        (from, to, at, stored, defs) = (old, goal, time, nowStored, nowDefs);
    }

    float Shown(double time)
    {
        var t = Math.Clamp((float)(time - at) / FillTime, 0, 1);
        return from + (to - from) * (1 - MathF.Pow(1 - t, 3));
    }

    /// <summary>Quanto resta de um brilho: 1 quando começa, 0 quando acaba ou ainda não começou.</summary>
    static float Left(double start, double time, float length) => time < start ? 0 : Math.Clamp(1 - (float)(time - start) / length, 0, 1);

    public void Draw(ImDrawListPtr dl, Vector2 pos, Vector2 size, Fight f, int nowStored, int nowDefs)
    {
        var s = Theme.Scale;
        var time = ImGui.GetTime();
        Follow(f, nowStored, nowDefs, time);
        var shown = Shown(time);
        var full = stored > 0 && shown >= parts - 0.01f;
        var breath = full ? 0.5f + 0.5f * MathF.Sin((float)time * 3) : 0;
        var gap = 4 * s;
        var w = (size.X - gap * (parts - 1)) / parts;
        var round = 2 * s;
        var all = Left(burst, time, BurstTime);

        for (var i = 0; i < parts; i++)
        {
            var a = pos + new Vector2(i * (w + gap), 0);
            var b = a + new Vector2(w, size.Y);
            var part = Math.Clamp(shown - i, 0, 1);
            var done = part >= 0.99f;
            dl.AddRectFilled(a, b, Theme.Surface2.U32(), round);
            if (part > 0) dl.AddRectFilled(a, new Vector2(a.X + w * part, b.Y), (full ? CoreFull.Mix(Edge, 0.15f * breath) : Core).U32(), round);
            if (full) dl.AddRect(a - new Vector2(s), b + new Vector2(s), Edge.Alpha(0.12f + 0.22f * breath).U32(), round + s, ImDrawFlags.None, 2 * s);
            dl.AddRect(a, b, Edge.Alpha(done ? 1 : part > 0 ? 0.7f : 0.22f).U32(), round, ImDrawFlags.None, MathF.Max(1, 1.2f * s));

            // plim: clarão no pedaço e um anel que se abre
            var k = MathF.Max(Left(flash[i], time, FlashTime), all);
            if (k <= 0) continue;
            dl.AddRectFilled(a, b, Shine.Alpha(0.9f * k * k).U32(), round);
            var grow = new Vector2((1 - k) * 5 * s);
            dl.AddRect(a - grow, b + grow, Shine.Alpha(0.8f * k).U32(), round + grow.X, ImDrawFlags.None, 1.5f * s);
        }

        // especial pronto: uma faixa de luz atravessa o medidor
        if (all <= 0) return;
        var x = pos.X - 10 * s + (size.X + 20 * s) * (1 - all);
        dl.PushClipRect(pos - new Vector2(0, 3 * s), pos + size + new Vector2(0, 3 * s), true);
        for (var j = 3; j >= 1; j--)
        {
            var half = j * 3 * s;
            var slant = new Vector2(3 * s, 0);
            dl.AddQuadFilled(new Vector2(x - half, pos.Y - 3 * s) + slant, new Vector2(x + half, pos.Y - 3 * s) + slant,
                new Vector2(x + half, pos.Y + size.Y + 3 * s) - slant, new Vector2(x - half, pos.Y + size.Y + 3 * s) - slant, Shine.Alpha(0.3f * all).U32());
        }
        dl.PopClipRect();
    }
}
