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
            var plugin = FindPluginInstance("CustomizePlus");
            if (plugin == null) { LastError = "Customize+ não encontrado."; return null; }
            var asm = plugin.GetType().Assembly;

            var services = Field(plugin, "_services") ?? throw new InvalidOperationException("sem _services");
            var managerType = asm.GetType("CustomizePlus.Profiles.ProfileManager") ?? throw new InvalidOperationException("sem ProfileManager");
            var getService = services.GetType().GetMethods(All)
                .First(m => m.Name == "GetService" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
                .MakeGenericMethod(managerType);
            var manager = getService.Invoke(services, null) ?? throw new InvalidOperationException("ProfileManager vazio");

            object? profile = null;
            if (Field(manager, "Profiles") is IEnumerable list)
                foreach (var p in list)
                    if (p != null && p.GetType().GetProperty("UniqueId")?.GetValue(p) is Guid g && g == id) { profile = p; break; }
            if (profile == null) { LastError = "Perfil não encontrado no Customize+."; return null; }
            return Describe(profile, id);
        }
        catch (Exception ex)
        {
            LastError = (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).Message;
            Plugin.Log.Warning(ex, "Falha ao ler o perfil do Customize+");
            return null;
        }
    }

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
