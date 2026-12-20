using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using K4os.Compression.LZ4.Legacy;

namespace McdfSnapshot;

/// <summary>O que foi lido de um personagem, antes de virar arquivo.</summary>
internal sealed class CharacterSnapshot
{
    public required string Name { get; init; }
    public required string World { get; init; }
    public DateTime Time { get; init; } = DateTime.Now;
    public string GlamourerData { get; set; } = string.Empty;
    public string CustomizePlusData { get; set; } = string.Empty;
    public string ManipulationData { get; set; } = string.Empty;

    /// <summary>Arquivo real em disco → caminhos do jogo.</summary>
    public Dictionary<string, HashSet<string>> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Caminho do jogo usado no lugar → caminhos do jogo substituídos.</summary>
    public Dictionary<string, HashSet<string>> Swaps { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Warnings { get; } = [];
}

internal sealed record SnapshotResult(string Path, int Files, int Swaps, long Bytes, List<string> Warnings);

/// <summary>
/// Formato MCDF versão 1, o mesmo do Mare Synchronos e derivados:
/// fluxo LZ4 (legado) com "MCDF", versão, tamanho + JSON do cabeçalho, e depois os arquivos em sequência.
/// </summary>
internal static partial class Mcdf
{
    private const byte Version = 1;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mdl", ".tex", ".mtrl", ".tmb", ".pap", ".avfx", ".atex", ".sklb", ".eid", ".phyb", ".pbd", ".scd", ".skp", ".shpk",
    };

    [GeneratedRegex(@"^[a-zA-Z]:[/\\]")]
    private static partial Regex RootedPath();

    /// <summary>Separa o que o Penumbra devolveu em arquivos de mod e trocas de caminho, ignorando o que é do jogo.</summary>
    public static void AddResources(CharacterSnapshot snap, Dictionary<string, HashSet<string>> resources)
    {
        foreach (var (rawResolved, rawGamePaths) in resources)
        {
            var resolved = rawResolved.Replace('\\', '/');
            var gamePaths = rawGamePaths
                .Select(g => g.Replace('\\', '/').ToLowerInvariant())
                .Where(g => AllowedExtensions.Contains(Path.GetExtension(g)))
                .Where(g => !string.Equals(g, resolved, StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.Ordinal);
            if (gamePaths.Count == 0)
                continue;

            var target = RootedPath().IsMatch(resolved) ? snap.Files : snap.Swaps;
            if (!target.TryGetValue(resolved, out var set))
                target[resolved] = set = new HashSet<string>(StringComparer.Ordinal);
            set.UnionWith(gamePaths);
        }
    }

    public static SnapshotResult Write(CharacterSnapshot snap, string outputPath, string description)
    {
        var warnings = new List<string>(snap.Warnings);

        // Um registro por conteúdo: arquivos iguais em caminhos diferentes viram um só.
        var byHash = new Dictionary<string, (string Path, long Length, HashSet<string> GamePaths)>(StringComparer.Ordinal);
        foreach (var (path, gamePaths) in snap.Files)
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                warnings.Add($"Arquivo sumiu do disco: {path}");
                continue;
            }
            if (info.Length > int.MaxValue)
            {
                warnings.Add($"Arquivo grande demais para MCDF: {path}");
                continue;
            }

            string hash;
            using (var fs = File.OpenRead(path))
                hash = Convert.ToHexString(SHA1.HashData(fs));

            if (byHash.TryGetValue(hash, out var existing))
                existing.GamePaths.UnionWith(gamePaths);
            else
                byHash[hash] = (path, info.Length, new HashSet<string>(gamePaths, StringComparer.Ordinal));
        }

        // Um caminho do jogo só pode apontar para um arquivo.
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in byHash.Values)
        {
            entry.GamePaths.RemoveWhere(g => !claimed.Add(g));
        }
        var files = byHash.Where(kv => kv.Value.GamePaths.Count > 0).ToList();

        var header = new McdfData
        {
            Description = description,
            GlamourerData = snap.GlamourerData,
            CustomizePlusData = snap.CustomizePlusData,
            ManipulationData = snap.ManipulationData,
            Files = files.Select(kv => new McdfFile(kv.Value.GamePaths.OrderBy(g => g).ToList(), (int)kv.Value.Length, kv.Key)).ToList(),
            FileSwaps = snap.Swaps
                .Select(kv => new McdfSwap(kv.Value.Where(g => !claimed.Contains(g)).OrderBy(g => g).ToList(), kv.Key))
                .Where(s => s.GamePaths.Count > 0)
                .ToList(),
        };

        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        var tmp = outputPath + ".tmp";
        long total = 0;
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var lz4 = new LZ4Stream(fs, LZ4StreamMode.Compress, LZ4StreamFlags.HighCompression))
            using (var writer = new BinaryWriter(lz4, Encoding.UTF8, leaveOpen: false))
            {
                writer.Write((byte)'M');
                writer.Write((byte)'C');
                writer.Write((byte)'D');
                writer.Write((byte)'F');
                writer.Write(Version);
                var json = JsonSerializer.SerializeToUtf8Bytes(header);
                writer.Write(json.Length);
                writer.Write(json);

                for (var i = 0; i < files.Count; i++)
                {
                    var (path, length, _) = files[i].Value;
                    var bytes = File.ReadAllBytes(path);
                    // O leitor confia no tamanho do cabeçalho; se o arquivo mudou, ajusta para não corromper o resto.
                    if (bytes.Length != length)
                        Array.Resize(ref bytes, (int)length);
                    writer.Write(bytes);
                    total += length;
                }
            }
            File.Move(tmp, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }

        return new SnapshotResult(outputPath, header.Files.Count, header.FileSwaps.Count, total, warnings);
    }

    // Os nomes das propriedades fazem parte do formato: não renomeie.
    private sealed class McdfData
    {
        public string Description { get; set; } = string.Empty;
        public string GlamourerData { get; set; } = string.Empty;
        public string CustomizePlusData { get; set; } = string.Empty;
        public string ManipulationData { get; set; } = string.Empty;
        public List<McdfFile> Files { get; set; } = [];
        public List<McdfSwap> FileSwaps { get; set; } = [];
    }

    private sealed record McdfFile(List<string> GamePaths, int Length, string Hash);

    private sealed record McdfSwap(List<string> GamePaths, string FileSwapPath);
}
