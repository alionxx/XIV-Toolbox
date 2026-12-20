using System.Collections;
using System.Reflection;
using Dalamud.Plugin;

namespace McdfSnapshot;

/// <summary>Perfil do Customize+ lido por dentro do plugin.</summary>
internal sealed record CPlusProfile(Guid Id, string Name, bool Temporary, string Json, string ShareCode);

/// <summary>
/// Lê perfis direto da memória do Customize+. A IPC oficial ("GetByUniqueId") ignora perfis temporários,
/// que é justamente como o PlayerSync/Mare aplica o C+ nos outros jogadores.
/// Tudo por reflexão: se o C+ mudar por dentro, devolve null e o resto do plugin segue funcionando.
/// Precisa rodar na thread do jogo.
/// </summary>
internal static class CPlusBridge
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static string LastError { get; set; } = string.Empty;

    public static CPlusProfile? Read(Guid id)
    {
        try
        {
            var profile = Profiles()?.FirstOrDefault(p => Prop(p, "UniqueId") is Guid g && g == id);
            if (profile == null) { LastError = LastError.Length > 0 ? LastError : "Perfil não encontrado no Customize+."; return null; }
            return Describe(profile, id);
        }
        catch (Exception ex)
        {
            Fail(ex);
            return null;
        }
    }

    /// <summary>
    /// Perfil temporário ligado a este personagem (é assim que o PlayerSync/Mare aplica o C+ dos outros).
    /// A IPC do C+ não enxerga esses perfis nem no "perfil ativo", então procura pelo nome e mundo.
    /// </summary>
    public static CPlusProfile? FindTemporary(string name, ushort worldId)
    {
        try
        {
            var list = Profiles();
            if (list == null) return null;
            foreach (var p in list)
                if (Matches(p, name, worldId))
                    return Describe(p, Prop(p, "UniqueId") is Guid g ? g : Guid.Empty);
            return null;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return null;
        }
    }

    /// <summary>Perfil temporário e ativo, ligado a este nome e mundo.</summary>
    internal static bool Matches(object p, string name, ushort worldId)
    {
        if (Prop(p, "IsTemporary") is not true || Prop(p, "Enabled") is false) return false;
        if (Prop(p, "Characters") is not IEnumerable chars) return false;
        foreach (var c in chars)
        {
            if (c == null) continue;
            var cName = Field(c, "PlayerName")?.ToString();
            var world = Field(c, "HomeWorld") is { } w ? (Prop(w, "Id") ?? Field(w, "Id")) : null;
            var worldOk = world is ushort wid && (wid == worldId || wid == ushort.MaxValue);
            if (worldOk && string.Equals(cName, name, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Lista de perfis do ProfileManager do C+ carregado.</summary>
    private static List<object>? Profiles()
    {
        var plugin = FindPluginInstance("CustomizePlus");
        if (plugin == null) { LastError = "Customize+ não encontrado."; return null; }
        var asm = plugin.GetType().Assembly;
        var services = Field(plugin, "_services") ?? throw new InvalidOperationException("sem _services");
        var managerType = asm.GetType("CustomizePlus.Profiles.ProfileManager") ?? throw new InvalidOperationException("sem ProfileManager");
        var getService = services.GetType().GetMethods(All)
            .First(m => m.Name == "GetService" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
            .MakeGenericMethod(managerType);
        var manager = getService.Invoke(services, null) ?? throw new InvalidOperationException("ProfileManager vazio");
        return Field(manager, "Profiles") is IEnumerable list ? list.Cast<object>().Where(p => p != null).ToList() : null;
    }

    private static void Fail(Exception ex)
    {
        LastError = (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).Message;
        Plugin.Log.Warning(ex, "Falha ao ler o perfil do Customize+");
    }

    private static object? Prop(object obj, string name) => obj.GetType().GetProperty(name, All)?.GetValue(obj);

    /// <summary>Transforma um perfil interno do C+ em JSON da IPC e no código de exportar.</summary>
    internal static CPlusProfile Describe(object profile, Guid id)
    {
        {
            var asm = profile.GetType().Assembly;
            var pt = profile.GetType();
            var name = pt.GetProperty("Name")?.GetValue(profile)?.ToString() ?? "Perfil";
            var temporary = pt.GetProperty("IsTemporary")?.GetValue(profile) is true;

            // JSON igual ao da IPC (o formato que SetTemporaryProfileOnCharacter aceita)
            var ipcType = asm.GetType("CustomizePlus.Api.Data.IPCCharacterProfile") ?? throw new InvalidOperationException("sem IPCCharacterProfile");
            var ipcProfile = ipcType.GetMethod("FromFullProfile", All)!.Invoke(null, [profile]) ?? throw new InvalidOperationException("conversão vazia");
            var settingsField = asm.GetType("CustomizePlus.Api.CustomizePlusIpc")?.GetField("_ipcProfileSerializerSettings", All);
            var settings = settingsField?.GetValue(null);
            var jsonConvert = settings?.GetType().Assembly.GetType("Newtonsoft.Json.JsonConvert") ?? typeof(Newtonsoft.Json.JsonConvert);
            string json;
            if (settings != null)
                json = (string)jsonConvert.GetMethod("SerializeObject", [typeof(object), settings.GetType()])!.Invoke(null, [ipcProfile, settings])!;
            else
                json = (string)jsonConvert.GetMethod("SerializeObject", [typeof(object)])!.Invoke(null, [ipcProfile])!;

            // código igual ao do botão "exportar" do C+ (importa na aba Templates)
            var share = asm.GetType("CustomizePlus.Core.Helpers.Base64Helper")?.GetMethod("ExportProfileToBase64", All)?.Invoke(null, [profile]) as string ?? string.Empty;

            LastError = string.Empty;
            return new CPlusProfile(id, name, temporary, json, share);
        }
    }

    /// <summary>Instância de outro plugin carregado (pela lista interna do Dalamud).</summary>
    private static object? FindPluginInstance(string internalName)
    {
        var dalamud = typeof(IDalamudPluginInterface).Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager");
        var serviceType = dalamud.GetType("Dalamud.Service`1")?.MakeGenericType(managerType!);
        var manager = serviceType?.GetMethod("Get", All)?.Invoke(null, null);
        if (manager?.GetType().GetProperty("InstalledPlugins", All)?.GetValue(manager) is not IEnumerable plugins) return null;
        foreach (var lp in plugins)
        {
            if (lp?.GetType().GetProperty("InternalName", All)?.GetValue(lp) as string != internalName) continue;
            if (Field(lp, "instance") is { } instance) return instance;
        }
        return null;
    }

    private static object? Field(object obj, string name)
    {
        for (var t = obj.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(name, All);
            if (f != null) return f.GetValue(obj);
        }
        return null;
    }
}
