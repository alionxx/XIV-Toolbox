using System;
using System.Collections.Generic;
using System.Text;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Glamourer.Api.Enums;
using Penumbra.Api;
using PenumbraIpc = Penumbra.Api.IpcSubscribers;
using GlamourerIpc = Glamourer.Api.IpcSubscribers;

namespace McdfSnapshot;

/// <summary>Chamadas aos outros plugins. Tudo aqui precisa rodar na thread do jogo.</summary>
internal sealed class Ipc
{
    // Chaves com que os clientes de sincronização (Mare e derivados) travam o estado do Glamourer
    // nos jogadores que eles aplicam. Sem a chave certa o Glamourer recusa a leitura.
    private static readonly uint[] GlamourerKeys =
    [
        0,
        0x6D617265, // "mare": Mare Synchronos, Lightless Sync, Snowcloak
        0x73796E63, // "sync": PlayerSync (MareSempiterne)
    ];

    private readonly PenumbraIpc.ApiVersion penumbraVersion;
    private readonly PenumbraIpc.GetGameObjectResourcePaths penumbraPaths;
    private readonly PenumbraIpc.GetMetaManipulations penumbraMeta;
    private readonly PenumbraIpc.GetGameObjectResourceTrees penumbraTrees;
    private readonly PenumbraIpc.GetModDirectory penumbraModDir;
    private readonly PenumbraIpc.GetModList penumbraModList;
    private readonly PenumbraIpc.InstallMod penumbraInstall;
    private readonly GlamourerIpc.ApiVersion glamourerVersion;
    private readonly GlamourerIpc.GetStateBase64 glamourerState;
    private readonly ICallGateSubscriber<(int, int)> customizeVersion;
    private readonly ICallGateSubscriber<ushort, (int, Guid?)> customizeActiveProfile;
    private readonly ICallGateSubscriber<Guid, (int, string?)> customizeProfile;
    private readonly ICallGateSubscriber<ushort, string, (int, Guid?)> customizeSetTemp;
    private readonly ICallGateSubscriber<ushort, int> customizeDeleteTemp;

    public Ipc(IDalamudPluginInterface pi)
    {
        penumbraVersion = new PenumbraIpc.ApiVersion(pi);
        penumbraPaths = new PenumbraIpc.GetGameObjectResourcePaths(pi);
        penumbraMeta = new PenumbraIpc.GetMetaManipulations(pi);
        penumbraTrees = new PenumbraIpc.GetGameObjectResourceTrees(pi);
        penumbraModDir = new PenumbraIpc.GetModDirectory(pi);
        penumbraModList = new PenumbraIpc.GetModList(pi);
        penumbraInstall = new PenumbraIpc.InstallMod(pi);
        glamourerVersion = new GlamourerIpc.ApiVersion(pi);
        glamourerState = new GlamourerIpc.GetStateBase64(pi);
        customizeVersion = pi.GetIpcSubscriber<(int, int)>("CustomizePlus.General.GetApiVersion");
        customizeActiveProfile = pi.GetIpcSubscriber<ushort, (int, Guid?)>("CustomizePlus.Profile.GetActiveProfileIdOnCharacter");
        customizeProfile = pi.GetIpcSubscriber<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId");
        customizeSetTemp = pi.GetIpcSubscriber<ushort, string, (int, Guid?)>("CustomizePlus.Profile.SetTemporaryProfileOnCharacter");
        customizeDeleteTemp = pi.GetIpcSubscriber<ushort, int>("CustomizePlus.Profile.DeleteTemporaryProfileOnCharacter");
    }

    public bool PenumbraAvailable => Try(() => penumbraVersion.Invoke().Breaking >= 5);
    public bool GlamourerAvailable => Try(() => glamourerVersion.Invoke().Major >= 1);
    public bool CustomizeAvailable => Try(() => customizeVersion.InvokeFunc().Item1 >= 1);

    /// <summary>Arquivo real em disco (ou outro caminho do jogo) → caminhos do jogo que ele substitui.</summary>
    public Dictionary<string, HashSet<string>>? GetResourcePaths(ushort objectIndex)
        => penumbraPaths.Invoke(objectIndex) is { Length: > 0 } r ? r[0] : null;

    public string GetMetaManipulations(ushort objectIndex)
        => Try(() => penumbraMeta.Invoke(objectIndex), string.Empty) ?? string.Empty;

    /// <summary>Árvore de recursos do personagem (por parte do corpo/equipamento), com nomes de itens.</summary>
    public ResourceTreeDto? GetResourceTree(ushort objectIndex)
        => penumbraTrees.Invoke(true, objectIndex) is { Length: > 0 } r ? r[0] : null;

    public string GetModDirectory() => Try(() => penumbraModDir.Invoke(), string.Empty) ?? string.Empty;

    /// <summary>Pasta do mod → nome do mod.</summary>
    public Dictionary<string, string> GetModList() => Try(() => penumbraModList.Invoke(), null) ?? new();

    public bool InstallMod(string path) => Try(() => penumbraInstall.Invoke(path) == Penumbra.Api.Enums.PenumbraApiEc.Success, false);

    public string? GetGlamourerState(ushort objectIndex, out GlamourerApiEc lastError)
    {
        lastError = GlamourerApiEc.ActorNotFound;
        foreach (var key in GlamourerKeys)
        {
            var (ec, state) = glamourerState.Invoke(objectIndex, key);
            lastError = ec;
            if (ec == GlamourerApiEc.Success && !string.IsNullOrEmpty(state))
                return state;
            if (ec != GlamourerApiEc.InvalidKey)
                break;
        }
        return null;
    }

    /// <summary>Perfil do Customize+ no formato que o MCDF espera (JSON em base64), ou vazio.</summary>
    public string GetCustomizePlus(IPlayerCharacter player)
        => GetCustomizePlusProfile(player) is { } p ? Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Json)) : string.Empty;

    /// <summary>
    /// Perfil do C+ no personagem. Primeiro procura o perfil temporário dele dentro do C+ (é como o PlayerSync
    /// aplica nos outros, e a IPC oficial não enxerga); depois o perfil salvo ativo, pela IPC.
    /// </summary>
    public CPlusProfile? GetCustomizePlusProfile(IPlayerCharacter player)
    {
        if (!CustomizeAvailable)
            return null;
        var objectIndex = player.ObjectIndex;
        return Try(() =>
        {
            CPlusBridge.LastError = string.Empty;
            if (CPlusBridge.FindTemporary(player.Name.TextValue, (ushort)player.HomeWorld.RowId) is { } temp)
                return temp;
            var (ec, id) = customizeActiveProfile.InvokeFunc(objectIndex);
            if (ec != 0 || id is not { } guid)
                return null;
            if (CPlusBridge.Read(guid) is { } p)
                return p;
            var (ec2, json) = customizeProfile.InvokeFunc(guid);
            return ec2 != 0 || string.IsNullOrEmpty(json) ? null : new CPlusProfile(guid, "Perfil", false, json, string.Empty);
        }, null);
    }

    /// <summary>Aplica um perfil temporário do C+ (some ao reiniciar o jogo). Devolve o código do C+ (0 = ok).</summary>
    public int ApplyCustomizePlus(ushort objectIndex, string json)
        => Try(() => customizeSetTemp.InvokeFunc(objectIndex, json).Item1, 255);

    public int RemoveCustomizePlus(ushort objectIndex)
        => Try(() => customizeDeleteTemp.InvokeFunc(objectIndex), 255);

    private static bool Try(Func<bool> f) => Try(f, false);

    private static T? Try<T>(Func<T> f, T? fallback)
    {
        try { return f(); }
        catch (Exception) { return fallback; }
    }
}
