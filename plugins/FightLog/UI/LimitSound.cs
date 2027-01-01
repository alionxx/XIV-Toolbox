using FFXIVClientStructs.FFXIV.Client.UI;

namespace FightLog.UI;

/// <summary>
/// Sons da barra de limit break do próprio jogo: um quando entra um block, outro quando a barra enche.
/// Os números são os que a janela de LB do FFXIV pede ao jogo; o volume é o dos sons de sistema.
/// </summary>
internal sealed unsafe class LimitSound
{
    public const uint Gain = 68, Full = 67;

    /// <summary>Trocado nos testes, que rodam sem o jogo.</summary>
    internal static Action<uint> Play = id => UIGlobals.PlaySoundEffect(id);

    readonly record struct State(int Rolls, int Marks, int MyStored, int MyDefs, int OppStored, int OppDefs);

    Fight? fight;
    State last;
    DateTime fullAt = DateTime.MaxValue;

    /// <summary>Compara com a última vez. Responde o que entrou: nada, um block ou a barra cheia.</summary>
    public (bool Block, bool Full) Follow(Fight f, FightResult r)
    {
        var now = new State(f.Turns.Sum(Rolls), f.Turns.Sum(t => (t.MySpecial ? 1 : 0) + (t.OppSpecial ? 1 : 0)), r.MyStored, r.MyDefenses, r.OppStored, r.OppDefenses);
        var old = last;
        last = now;
        // outra luta: só guarda. Desfazer um roll ou tirar um especial também mexe na barra, mas ninguém ganhou nada
        if (f != fight) { fight = f; return default; }
        if (now == old || now.Rolls < old.Rolls || now.Marks < old.Marks) return default;
        var max = f.Rules.DefensesForSpecial;
        var (b1, f1) = Side(old.MyStored, old.MyDefs, now.MyStored, now.MyDefs, max);
        var (b2, f2) = Side(old.OppStored, old.OppDefs, now.OppStored, now.OppDefs, max);
        return (b1 || b2, f1 || f2);
    }

    static (bool, bool) Side(int stored, int defs, int nowStored, int nowDefs, int max)
    {
        // com o limite já guardado, fechar outro especial só volta as defesas ao começo
        if (nowStored > stored || (nowStored == stored && stored > 0 && max > 1 && defs == max - 1 && nowDefs == 0)) return (false, true);
        return (nowStored == stored && nowDefs == defs + 1, false);
    }

    static int Rolls(Turn t) => (t.MyAttack != null ? 1 : 0) + (t.MyDefense != null ? 1 : 0) + (t.OppAttack != null ? 1 : 0) + (t.OppDefense != null ? 1 : 0);

    /// <summary>A barra corre até encher e só então toca o som de cheia, junto com o brilho.</summary>
    public void Start(bool full)
    {
        Play(Gain);
        if (full) fullAt = DateTime.UtcNow.AddSeconds(LimitGauge.FillTime);
    }

    public void Tick()
    {
        if (DateTime.UtcNow < fullAt) return;
        fullAt = DateTime.MaxValue;
        Play(Full);
    }
}
