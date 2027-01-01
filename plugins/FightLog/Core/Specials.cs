namespace FightLog.Core;

/// <summary>Marcar o especial à mão (regras em que o lutador escolhe quando gastar): no ataque que já saiu ou no próximo.</summary>
public static class Specials
{
    /// <summary>Um ataque que pode levar o especial. Roll = null quando ele ainda não saiu.</summary>
    public readonly record struct Target(int Turn, int? Roll, bool On, bool Can);

    /// <summary>O último ataque que este lado já rolou; null se ainda não atacou.</summary>
    public static Target? Last(Fight f, FightResult r, Side s)
    {
        var i = f.Turns.FindLastIndex(t => t.Get(s, true) != null);
        if (i < 0) return null;
        var on = Get(f, i, s);
        return new Target(i, f.Turns[i].Get(s, true), on, on || Works(f, r, i, s));
    }

    /// <summary>O próximo ataque deste lado, que ainda não saiu; null antes da iniciativa ou depois do KO.</summary>
    public static Target? Next(Fight f, FightResult r, Side s)
    {
        if (r.Next is not { } slot) return null;
        var i = slot.Turn;
        while (i < f.Turns.Count && f.Turns[i].Get(s, true) != null) i++;
        var on = Get(f, i, s);
        // um ataque já rolado, esperando a defesa, gasta o especial antes deste
        var left = Stored(r, s) - (Pending(f, r, s) && Get(f, slot.Turn, s) ? 1 : 0);
        return new Target(i, null, on, on || left > 0);
    }

    public static void Set(Fight f, int turn, Side s, bool on)
    {
        while (f.Turns.Count <= turn) f.Turns.Add(new Turn());
        if (s == Side.Me) f.Turns[turn].MySpecial = on; else f.Turns[turn].OppSpecial = on;
    }

    static bool Get(Fight f, int turn, Side s) => turn < f.Turns.Count && (s == Side.Me ? f.Turns[turn].MySpecial : f.Turns[turn].OppSpecial);
    static int Stored(FightResult r, Side s) => s == Side.Me ? r.MyStored : r.OppStored;
    static bool Pending(Fight f, FightResult r, Side s) => r.Next is { } n && n.Attacker == s && n.Turn < f.Turns.Count && f.Turns[n.Turn].Get(s, true) != null;

    /// <summary>Havia um especial guardado quando este ataque saiu?</summary>
    static bool Works(Fight f, FightResult r, int turn, Side s)
    {
        if (Pending(f, r, s) && r.Next!.Value.Turn == turn) return Stored(r, s) > 0;
        Set(f, turn, s, true);
        var t = Engine.Compute(f).Turns[turn];
        Set(f, turn, s, false);
        return (s == Side.Me ? t.Mine : t.Theirs).Used;
    }
}
