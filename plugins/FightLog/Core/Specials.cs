namespace FightLog.Core;

/// <summary>Marcar o especial à mão (regras em que o lutador escolhe quando gastar). Sempre depois do roll: "foi especial".</summary>
public static class Specials
{
    /// <summary>O último ataque de um lado. Can = pode ser marcado: está marcado, ou havia um especial guardado quando ele saiu.</summary>
    public readonly record struct Target(int Turn, int Roll, bool On, bool Can);

    /// <summary>O último ataque que este lado já rolou; null se ainda não atacou.</summary>
    public static Target? Last(Fight f, FightResult r, Side s)
    {
        var i = f.Turns.FindLastIndex(t => t.Get(s, true) != null);
        if (i < 0) return null;
        var on = s == Side.Me ? f.Turns[i].MySpecial : f.Turns[i].OppSpecial;
        return new Target(i, f.Turns[i].Get(s, true)!.Value, on, on || Works(f, r, i, s));
    }

    public static void Set(Fight f, int turn, Side s, bool on)
    {
        if (turn >= f.Turns.Count) return;   // o turno foi apagado enquanto isso
        if (s == Side.Me) f.Turns[turn].MySpecial = on; else f.Turns[turn].OppSpecial = on;
    }

    /// <summary>Havia um especial guardado quando este ataque saiu?</summary>
    static bool Works(Fight f, FightResult r, int turn, Side s)
    {
        // ainda esperando a defesa: vale o que está guardado agora
        if (r.Next is { } n && n.Turn == turn && n.Attacker == s) return (s == Side.Me ? r.MyStored : r.OppStored) > 0;
        Set(f, turn, s, true);
        var t = Engine.Compute(f).Turns[turn];
        Set(f, turn, s, false);
        return (s == Side.Me ? t.Mine : t.Theirs).Used;
    }
}
