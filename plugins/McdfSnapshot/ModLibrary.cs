using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace McdfSnapshot;

/// <summary>
/// Índice dos mods instalados no seu Penumbra, para reconhecer arquivos de outros jogadores.
/// Os arquivos que chegam pela sincronização (PlayerSync/Mare) perdem o nome do mod, mas o conteúdo é o mesmo:
/// se você tem o mesmo mod, o arquivo bate byte a byte com um dos seus.
/// Para não ler a biblioteca inteira, só compara arquivos do mesmo tamanho, e primeiro só o começo deles.
/// </summary>
internal sealed class ModLibrary
{
    private const int QuickBytes = 64 * 1024;

    private static readonly HashSet<string> SkipExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".txt", ".md", ".bak", ".ini", ".url", ".pdf", ".zip", ".rar", ".7z",
    };

    private readonly object gate = new();
    private Dictionary<long, List<string>> bySize = new();
    private Dictionary<string, string> modNames = new(StringComparer.OrdinalIgnoreCase);
    private string modDirectory = string.Empty;
    private readonly ConcurrentDictionary<string, string> quickCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> fullCache = new(StringComparer.OrdinalIgnoreCase);
    private Task? building;

    public bool Ready { get; private set; }
    public bool Building => building is { IsCompleted: false };
    public int FileCount { get; private set; }
    public int ModCount { get; private set; }
    public DateTime BuiltAt { get; private set; }
    public string Error { get; private set; } = string.Empty;

    /// <summary>Lê a lista de arquivos dos mods em segundo plano. Os dados do Penumbra precisam vir da thread do jogo.</summary>
    public Task Build(string directory, Dictionary<string, string> names)
    {
        lock (gate)
        {
            if (Building) return building!;
            building = Task.Run(() => DoBuild(directory, names));
            return building;
        }
    }

    private void DoBuild(string directory, Dictionary<string, string> names)
    {
        try
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                Error = "Não achei a pasta de mods do Penumbra.";
                return;
            }
            var map = new Dictionary<long, List<string>>();
            var count = 0;
            var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var info in new DirectoryInfo(directory).EnumerateFiles("*", opts))
            {
                if (SkipExt.Contains(info.Extension) || info.Length == 0) continue;
                if (!map.TryGetValue(info.Length, out var list)) map[info.Length] = list = [];
                list.Add(info.FullName);
                count++;
            }
            lock (gate)
            {
                bySize = map;
                modNames = new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
                modDirectory = Path.GetFullPath(directory).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            }
            FileCount = count;
            ModCount = names.Count;
            BuiltAt = DateTime.Now;
            Error = string.Empty;
            Ready = true;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Plugin.Log.Warning(ex, "Falha ao ler a pasta de mods");
        }
    }

    /// <summary>Nome do seu mod que tem exatamente este arquivo, ou null. Roda fora da thread do jogo.</summary>
    public string? Identify(string file)
    {
        if (!Ready) return null;
        Dictionary<long, List<string>> map;
        string root;
        lock (gate) { map = bySize; root = modDirectory; }

        string full;
        try { full = Path.GetFullPath(file); }
        catch { return null; }

        // arquivo que já é de um mod seu (jogador usando a sua coleção)
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return NameOf(full, root);

        long len;
        try { len = new FileInfo(full).Length; }
        catch { return null; }
        if (!map.TryGetValue(len, out var candidates)) return null;

        var quick = QuickHash(full);
        if (quick == null) return null;
        string? fullHash = null;
        foreach (var c in candidates)
        {
            if (QuickHash(c) != quick) continue;
            fullHash ??= FullHash(full);
            if (fullHash != null && FullHash(c) == fullHash)
                return NameOf(c, root);
        }
        return null;
    }

    private string NameOf(string path, string root)
    {
        var rel = path[root.Length..];
        var sep = rel.IndexOfAny(['\\', '/']);
        var folder = sep > 0 ? rel[..sep] : rel;
        lock (gate)
            return modNames.TryGetValue(folder, out var name) && !string.IsNullOrWhiteSpace(name) ? name : folder;
    }

    private string? QuickHash(string path) => Cached(quickCache, path, () =>
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buf = new byte[(int)Math.Min(QuickBytes, fs.Length)];
        fs.ReadExactly(buf);
        return Convert.ToHexString(SHA1.HashData(buf));
    });

    private string? FullHash(string path) => Cached(fullCache, path, () =>
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA1.HashData(fs));
    });

    private static string? Cached(ConcurrentDictionary<string, string> cache, string path, Func<string> compute)
    {
        if (cache.TryGetValue(path, out var h)) return h;
        try
        {
            h = compute();
            cache[path] = h;
            return h;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Esquece os resumos guardados (quando os mods mudaram).</summary>
    public void ClearCache()
    {
        quickCache.Clear();
        fullCache.Clear();
    }
}
