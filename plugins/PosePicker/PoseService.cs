using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using Lumina.Excel.Sheets;
using Chara = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using PoseType = FFXIVClientStructs.FFXIV.Client.Game.Control.EmoteController.PoseType;
using Posture = FFXIVClientStructs.FFXIV.Client.Game.Control.EmoteController.Posture;

namespace PosePicker;

/// <summary>
/// Lê a pose do seu personagem e troca para a variante pedida.
/// A troca usa o mesmo emote do /cpose, repetido até chegar na pose escolhida,
/// então é exatamente o que aconteceria se você digitasse /cpose várias vezes.
/// Tudo roda no Framework.Update (thread do jogo); a janela só lê os valores guardados aqui.
/// </summary>
internal sealed unsafe class PoseService
{
    /// <summary>Linha "Change Pose" da planilha Emote. É procurada pelo comando; 90 se não achar.</summary>
    private readonly ushort changePoseEmote;

    private readonly Configuration cfg;

    // ---------- estado lido a cada quadro ----------
    public bool InGame { get; private set; }
    public PoseType? Type { get; private set; }
    public int Current { get; private set; }
    public int Count { get; private set; }

    /// <summary>Quantas poses cada tipo tem (para a tela de nomes). 0 = ainda não lido.</summary>
    public readonly int[] Counts = new int[8];

    public bool HasChoices => InGame && Type != null && Count > 1;

    // ---------- troca em andamento ----------
    public int? Target { get; private set; }
    public int StepsDone { get; private set; }
    public int StepsTotal { get; private set; }
    public bool LastFailed { get; private set; }

    private PoseType targetType;
    private int stateAtPress = -1;
    private DateTime pressedAt;
    private DateTime changedAt;
    private int pendingRequest = -1;

    public PoseService(Configuration cfg)
    {
        this.cfg = cfg;
        changePoseEmote = FindChangePoseEmote();
    }

    private static ushort FindChangePoseEmote()
    {
        try
        {
            foreach (var e in Plugin.DataManager.GetExcelSheet<Emote>())
            {
                if (e.TextCommand.ValueNullable is not { } tc) continue;
                var cmd = tc.Command.ExtractText();
                var shortCmd = tc.ShortCommand.ExtractText();
                if (cmd == "/changepose" || shortCmd == "/cpose")
                    return (ushort)e.RowId;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Emote sheet");
        }
        return 90;
    }

    /// <summary>Pede para ir até a pose (índice começando em 0). Pode ser chamado de qualquer thread.</summary>
    public void Request(int index) => pendingRequest = index;

    public void Cancel()
    {
        pendingRequest = -1;
        Target = null;
    }

    public static string TypeKey(PoseType t) => t.ToString();

    public string NameFor(PoseType t, int index) =>
        cfg.PoseNames.TryGetValue($"{TypeKey(t)}:{index}", out var n) && !string.IsNullOrWhiteSpace(n)
            ? n
            : Loc.F("Pose {0}", index + 1);

    public static string Label(PoseType t) => t switch
    {
        PoseType.Idle => Loc.T("Em pé"),
        PoseType.WeaponDrawn => Loc.T("Arma em punho"),
        PoseType.Sit => Loc.T("Sentado na cadeira"),
        PoseType.GroundSit => Loc.T("Sentado no chão"),
        PoseType.Doze => Loc.T("Deitado"),
        PoseType.Umbrella => Loc.T("Guarda-chuva"),
        PoseType.Accessory => Loc.T("Acessório"),
        _ => Loc.T("Arma especial"),
    };

    public void Tick()
    {
        var player = Plugin.ObjectTable.LocalPlayer;
        if (player == null || player.Address == nint.Zero)
        {
            InGame = false;
            Type = null;
            Count = 0;
            Target = null;
            return;
        }

        InGame = true;
        var chara = (Chara*)player.Address;
        var ec = &chara->EmoteController;

        var type = ResolveType(ec, (player.StatusFlags & StatusFlags.WeaponOut) != 0);
        if (type is { } tt && !cfg.ShowStanding && tt is PoseType.Idle or PoseType.WeaponDrawn)
            type = null;

        Type = type;
        Current = ec->CPoseState;
        Count = type is { } t ? CountFor(t) : 0;

        // contagens de todos os tipos, para a tela de nomes (são fixas, basta ler uma vez)
        for (var i = 0; i < Counts.Length; i++)
            if (Counts[i] == 0) Counts[i] = SafeCount((PoseType)i);

        // novo pedido vindo da janela ou do comando
        var req = pendingRequest;
        if (req >= 0)
        {
            pendingRequest = -1;
            if (type is { } rt && req < Count && req != Current)
            {
                targetType = rt;
                Target = req;
                StepsDone = 0;
                StepsTotal = (req - Current + Count) % Count;
                stateAtPress = -1;
                LastFailed = false;
                changedAt = DateTime.MinValue;
            }
        }

        Step(type);
    }

    private void Step(PoseType? type)
    {
        if (Target is not { } target) return;

        // levantou, sentou em outro lugar, montou...: desiste sem reclamar
        if (type != targetType)
        {
            Target = null;
            return;
        }

        if (Current == target)
        {
            Target = null;
            return;
        }

        var now = DateTime.UtcNow;

        // esperando a última troca aparecer no personagem
        if (stateAtPress >= 0)
        {
            if (Current != stateAtPress)
            {
                stateAtPress = -1;
                changedAt = now;
            }
            else if (now - pressedAt > TimeSpan.FromSeconds(2.5))
            {
                // o jogo ignorou: tenta de novo, mas não para sempre
                stateAtPress = -1;
                changedAt = now;
                if (StepsDone > StepsTotal + 3)
                {
                    Fail();
                    return;
                }
            }
            else return;
        }

        if (now - changedAt < TimeSpan.FromMilliseconds(Math.Clamp(cfg.StepDelayMs, 150, 2000)))
            return;

        var em = EmoteManager.Instance();
        if (em == null)
        {
            Fail();
            return;
        }
        if (!em->CanExecuteEmote(changePoseEmote))
            return; // ocupado (animação, conjurando...): tenta no próximo quadro

        stateAtPress = Current;
        pressedAt = now;
        if (em->ExecuteEmote(changePoseEmote, null))
            StepsDone++;
        else
            stateAtPress = -1;

        if (StepsDone > StepsTotal + 3) Fail();
    }

    private void Fail()
    {
        Target = null;
        LastFailed = true;
        Plugin.Log.Warning("Pose change gave up");
    }

    private static PoseType? ResolveType(EmoteController* ec, bool weaponOut)
    {
        switch (ec->GetPosture())
        {
            case Posture.SittingOnGround: return PoseType.GroundSit;
            case Posture.SittingInChair: return PoseType.Sit;
            case Posture.Dozing: return PoseType.Doze;
            case Posture.Normal: break;
            default: return null; // montado, nadando, mergulhando
        }

        var t = ec->CurrentPoseType;
        if (t is PoseType.Sit or PoseType.GroundSit or PoseType.Doze)
            t = weaponOut ? PoseType.WeaponDrawn : PoseType.Idle;
        return (int)t <= (int)PoseType.AvalancheGatlingGun ? t : null;
    }

    private int CountFor(PoseType t)
    {
        var n = SafeCount(t);
        if ((int)t < Counts.Length && n > 0) Counts[(int)t] = n;
        return n;
    }

    private static int SafeCount(PoseType t)
    {
        // o jogo devolve o último índice válido (quantidade - 1), não a quantidade
        try { return EmoteController.GetAvailablePoses(t) + 1; }
        catch { return 0; }
    }
}
