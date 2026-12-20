using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace McdfSnapshot;

internal sealed record PmpResult(string Path, int Files, int Swaps, int Meta, long Bytes, List<string> Warnings);

/// <summary>Mod do Penumbra (.pmp): um zip com meta.json, default_mod.json e os arquivos.</summary>
internal static class Pmp
{
    /// <param name="files">Caminho do jogo → arquivo em disco.</param>
    /// <param name="swaps">Caminho do jogo → outro caminho do jogo.</param>
    public static PmpResult Write(string path, string modName, string description,
        IReadOnlyDictionary<string, string> files, IReadOnlyDictionary<string, string> swaps, JArray? manipulations)
    {
        var warnings = new List<string>();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";

        var fileMap = new JObject();
        var stored = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // arquivo em disco → caminho no zip
        long bytes = 0;
        var written = 0;

        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var (gamePath, source) in files.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (!stored.TryGetValue(source, out var rel))
                {
                    if (!File.Exists(source))
                    {
                        warnings.Add($"Arquivo sumiu antes de exportar: {gamePath}");
                        continue;
                    }
                    rel = "files/" + gamePath;
                    var entry = zip.CreateEntry(rel, CompressionLevel.Optimal);
                    using (var es = entry.Open())
                    using (var fs = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        fs.CopyTo(es);
                        bytes += fs.Length;
                    }
                    stored[source] = rel;
                    written++;
                }
                fileMap[gamePath] = rel.Replace('/', '\\');
            }

            var swapMap = new JObject();
            foreach (var (gamePath, target) in swaps.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                swapMap[gamePath] = target;

            var meta = new JObject
            {
                ["FileVersion"] = 3,
                ["Name"] = modName,
                ["Author"] = "Desconhecido",
                ["Description"] = description,
                ["Version"] = string.Empty,
                ["Website"] = string.Empty,
                ["ModTags"] = new JArray(),
            };
            var defaultMod = new JObject
            {
                ["Name"] = string.Empty,
                ["Priority"] = 0,
                ["Files"] = fileMap,
                ["FileSwaps"] = swapMap,
                ["Manipulations"] = manipulations ?? new JArray(),
            };
            WriteText(zip, "meta.json", meta.ToString(Formatting.Indented));
            WriteText(zip, "default_mod.json", defaultMod.ToString(Formatting.Indented));
        }

        File.Move(tmp, path, true);
        return new PmpResult(path, written, swaps.Count, manipulations?.Count ?? 0, bytes, warnings);
    }

    private static void WriteText(ZipArchive zip, string name, string text)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open());
        w.Write(text);
    }

    /// <summary>
    /// Converte os ajustes "meta" (o base64 que o Penumbra entrega para o MCDF) no JSON que um mod usa.
    /// O formato é interno do Penumbra, então quem converte é o próprio Penumbra (por reflexão).
    /// Devolve null se não conseguir.
    /// </summary>
    public static JArray? ConvertMeta(string base64, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrEmpty(base64)) return new JArray();
        try
        {
            var metaApi = AssemblyLoadContext.All
                .SelectMany(c => c.Assemblies)
                .Where(a => a.GetName().Name == "Penumbra")
                .Select(a => a.GetType("Penumbra.Api.Api.MetaApi"))
                .LastOrDefault(t => t != null);
            if (metaApi == null) { error = "Penumbra não encontrado."; return null; }

            var convert = metaApi.GetMethod("ConvertManips", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            if (convert == null) { error = "Esta versão do Penumbra mudou a conversão."; return null; }

            var args = new object?[] { base64, null, null };
            if (convert.Invoke(null, args) is not true || args[1] is not { } dict) { error = "O Penumbra não entendeu os dados."; return null; }

            // serializa com o Newtonsoft do próprio Penumbra, que conhece o conversor do tipo
            var converterAttr = dict.GetType().GetCustomAttributes(true).FirstOrDefault(a => a.GetType().Name == "JsonConverterAttribute");
            var jsonConvert = (converterAttr?.GetType().Assembly ?? typeof(JsonConvert).Assembly).GetType("Newtonsoft.Json.JsonConvert");
            var serialize = jsonConvert?.GetMethod("SerializeObject", [typeof(object)]);
            if (serialize?.Invoke(null, [dict]) is not string json) { error = "Falha ao converter."; return null; }
            return JToken.Parse(json) as JArray ?? new JArray();
        }
        catch (Exception ex)
        {
            error = (ex.InnerException ?? ex).Message;
            Plugin.Log.Warning(ex, "Falha ao converter os ajustes meta");
            return null;
        }
    }
}
