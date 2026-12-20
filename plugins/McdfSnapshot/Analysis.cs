using System.Text.RegularExpressions;
using Dalamud.Interface;
using Penumbra.Api;

namespace McdfSnapshot;

internal enum PartKind
{
    Body, Hair, Face, Ears, Tail,
    Head, Top, Hands, Legs, Feet,
    Earring, Neck, Wrist, Ring,
    Weapon, Skeleton, Other,
}

/// <summary>Um arquivo que o personagem está usando: o caminho do jogo e de onde ele vem de verdade.</summary>
internal sealed class ResourceEntry
{
    public required string GamePath { get; init; }

    /// <summary>Arquivo em disco (mod), outro caminho do jogo (troca) ou o próprio caminho (original).</summary>
    public required string ActualPath { get; init; }

    public bool IsFile { get; init; }
    public bool IsSwap { get; init; }
    public bool IsModded => IsFile || IsSwap;
    public long Size { get; set; }

    /// <summary>Nome do mod instalado em que o mesmo arquivo foi encontrado.</summary>
    public string? ModName { get; set; }

    /// <summary>Já tentou reconhecer (com ou sem sucesso).</summary>
    public bool Checked { get; set; }
}

internal sealed class Part
{
    public required PartKind Kind { get; init; }
    public List<string> Items { get; } = [];
    public List<ResourceEntry> Entries { get; } = [];
    public string Title => Analysis.Title(Kind);
    public FontAwesomeIcon Icon => Analysis.Icon(Kind);
    public int Modded => Entries.Count(e => e.IsModded);
    public int Files => Entries.Count(e => e.IsFile);
    public int Swaps => Entries.Count(e => e.IsSwap);
    public long Bytes => Entries.Where(e => e.IsFile).Sum(e => e.Size);
}

/// <summary>O que um personagem está usando, separado por parte do corpo e do equipamento.</summary>
internal sealed partial class Analysis
{
    public required string Name { get; init; }
    public required string World { get; init; }
    public required ushort ObjectIndex { get; init; }
    public DateTime Time { get; init; } = DateTime.Now;
    public List<Part> Parts { get; } = [];

    /// <summary>Ajustes "meta" do Penumbra (base64), como o MCDF guarda.</summary>
    public string Meta { get; set; } = string.Empty;

    /// <summary>Perfil ativo do Customize+ dele, se houver.</summary>
    public CPlusProfile? CPlus { get; set; }

    public string BodyGuess { get; set; } = string.Empty;
    public string BodyReason { get; set; } = string.Empty;

    // reconhecimento dos mods (feito em segundo plano)
    public volatile int IdentifyTotal;
    public volatile int IdentifyDone;
    public volatile bool Identifying;

    public IEnumerable<ResourceEntry> AllEntries => Parts.SelectMany(p => p.Entries);
    public int ModdedFiles => AllEntries.Where(e => e.IsFile).Select(e => e.GamePath).Distinct().Count();
    public int ModdedSwaps => AllEntries.Where(e => e.IsSwap).Select(e => e.GamePath).Distinct().Count();

    // ===================== montagem a partir da árvore do Penumbra =====================
    [GeneratedRegex(@"^[a-zA-Z]:[/\\]")]
    private static partial Regex Rooted();

    [GeneratedRegex(@"c\d{4}[ea]\d{4}_(met|top|glv|dwn|sho|ear|nek|wrs|rir|ril)(?:[_.]|$)")]
    private static partial Regex GearSlot();

    private static readonly HashSet<string> SkeletonExt = new(StringComparer.OrdinalIgnoreCase) { ".sklb", ".skp", ".phyb", ".pbd", ".eid", ".tmb", ".pap" };

    public static Analysis Build(string name, string world, ushort index, ResourceTreeDto tree, string meta)
    {
        var a = new Analysis { Name = name, World = world, ObjectIndex = index, Meta = meta };
        var parts = new Dictionary<PartKind, Part>();
        var seen = new Dictionary<PartKind, HashSet<string>>();

        Part Get(PartKind k)
        {
            if (!parts.TryGetValue(k, out var p))
            {
                parts[k] = p = new Part { Kind = k };
                seen[k] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            return p;
        }

        void Walk(ResourceNodeDto node, PartKind? inherited, bool top)
        {
            var gamePath = Norm(node.GamePath);
            var actual = StripPrefix(node.ActualPath ?? string.Empty);
            var kind = (gamePath.Length > 0 ? Classify(gamePath) : null) ?? inherited ?? PartKind.Other;

            if (top)
            {
                var label = node.Name;
                if (!string.IsNullOrWhiteSpace(label) && !label.StartsWith("Model #") && !label.StartsWith("IMC #"))
                {
                    var p = Get(kind);
                    if (!p.Items.Contains(label)) p.Items.Add(label);
                }
            }

            if (gamePath.Length > 0 && actual.Length > 0)
            {
                var p = Get(kind);
                if (seen[kind].Add(gamePath))
                {
                    var isFile = Rooted().IsMatch(actual);
                    var isSwap = !isFile && !string.Equals(Norm(actual), gamePath, StringComparison.OrdinalIgnoreCase);
                    p.Entries.Add(new ResourceEntry { GamePath = gamePath, ActualPath = isFile ? actual : Norm(actual), IsFile = isFile, IsSwap = isSwap });
                }
            }

            foreach (var c in node.Children ?? [])
                Walk(c, kind, false);
        }

        foreach (var n in tree.Nodes ?? [])
            Walk(n, null, true);

        a.Parts.AddRange(parts.Values.Where(p => p.Entries.Count > 0).OrderBy(p => (int)p.Kind));
        a.GuessBody();
        return a;
    }

    private static string Norm(string? p) => (p ?? string.Empty).Replace('\\', '/').ToLowerInvariant();

    /// <summary>O Penumbra às vezes prefixa caminhos com "|coleção|".</summary>
    private static string StripPrefix(string p)
    {
        if (p.Length > 0 && p[0] == '|')
        {
            var end = p.IndexOf('|', 1);
            if (end > 0) return p[(end + 1)..];
        }
        return p;
    }

    public static PartKind? Classify(string gamePath)
    {
        if (SkeletonExt.Contains(Path.GetExtension(gamePath))) return PartKind.Skeleton;
        if (gamePath.Contains("/obj/hair/")) return PartKind.Hair;
        if (gamePath.Contains("/obj/face/") || gamePath.Contains("decal_face")) return PartKind.Face;
        if (gamePath.Contains("/obj/zear/")) return PartKind.Ears;
        if (gamePath.Contains("/obj/tail/")) return PartKind.Tail;
        if (gamePath.Contains("/obj/body/")) return PartKind.Body;
        if (gamePath.StartsWith("chara/weapon/")) return PartKind.Weapon;
        var m = GearSlot().Match(gamePath);
        if (m.Success)
        {
            return m.Groups[1].Value switch
            {
                "met" => PartKind.Head,
                "top" => PartKind.Top,
                "glv" => PartKind.Hands,
                "dwn" => PartKind.Legs,
                "sho" => PartKind.Feet,
                "ear" => PartKind.Earring,
                "nek" => PartKind.Neck,
                "wrs" => PartKind.Wrist,
                _ => PartKind.Ring,
            };
        }
        return null;
    }

    public static string Title(PartKind k) => k switch
    {
        PartKind.Body => "Corpo e pele",
        PartKind.Hair => "Cabelo",
        PartKind.Face => "Rosto",
        PartKind.Ears => "Orelhas",
        PartKind.Tail => "Cauda",
        PartKind.Head => "Cabeça",
        PartKind.Top => "Roupa (tronco)",
        PartKind.Hands => "Mãos",
        PartKind.Legs => "Pernas",
        PartKind.Feet => "Pés",
        PartKind.Earring => "Brincos",
        PartKind.Neck => "Colar",
        PartKind.Wrist => "Pulseiras",
        PartKind.Ring => "Anéis",
        PartKind.Weapon => "Armas",
        PartKind.Skeleton => "Esqueleto, física e animações",
        _ => "Outros",
    };

    public static FontAwesomeIcon Icon(PartKind k) => k switch
    {
        PartKind.Body => FontAwesomeIcon.Child,
        PartKind.Hair => FontAwesomeIcon.Cut,
        PartKind.Face => FontAwesomeIcon.Smile,
        PartKind.Ears or PartKind.Tail => FontAwesomeIcon.Paw,
        PartKind.Head => FontAwesomeIcon.HardHat,
        PartKind.Top => FontAwesomeIcon.Tshirt,
        PartKind.Hands => FontAwesomeIcon.HandPaper,
        PartKind.Legs => FontAwesomeIcon.Socks,
        PartKind.Feet => FontAwesomeIcon.ShoePrints,
        PartKind.Earring or PartKind.Neck => FontAwesomeIcon.Gem,
        PartKind.Wrist or PartKind.Ring => FontAwesomeIcon.Ring,
        PartKind.Weapon => FontAwesomeIcon.Shield,
        PartKind.Skeleton => FontAwesomeIcon.Bone,
        _ => FontAwesomeIcon.Cubes,
    };

    // ===================== palpite do corpo =====================
    private static readonly (Regex Pattern, string Name)[] BodyHints =
    [
        (new Regex(@"bibo", RegexOptions.IgnoreCase), "Bibo+"),
        (new Regex(@"gen3", RegexOptions.IgnoreCase), "Gen3"),
        (new Regex(@"gen2", RegexOptions.IgnoreCase), "Gen2"),
        (new Regex(@"tbse", RegexOptions.IgnoreCase), "TBSE"),
        (new Regex(@"(^|[/_\-. ])yab([/_\-. ]|$)", RegexOptions.IgnoreCase), "YAB"),
        (new Regex(@"(^|[/_\-. ])rue([/_\-. ]|$)", RegexOptions.IgnoreCase), "Rue"),
        (new Regex(@"otopop", RegexOptions.IgnoreCase), "Otopop"),
        (new Regex(@"pythia", RegexOptions.IgnoreCase), "Pythia"),
        (new Regex(@"(^|[/_\-. ])lava(bod)?([/_\-. ]|$)", RegexOptions.IgnoreCase), "Lava"),
        (new Regex(@"hrbody|hroth.?body", RegexOptions.IgnoreCase), "HRBody"),
    ];

    /// <summary>Tenta adivinhar o corpo pelos nomes dos caminhos (materiais e texturas costumam ter o nome do corpo).</summary>
    public void GuessBody()
    {
        var texts = AllEntries.SelectMany(e => new[] { e.GamePath, e.IsFile ? string.Empty : e.ActualPath, e.ModName ?? string.Empty })
            .Concat(AllEntries.Where(e => e.IsFile).Select(e => e.ActualPath))
            .Where(t => t.Length > 0)
            .ToList();
        foreach (var (pattern, label) in BodyHints)
        {
            var hit = texts.FirstOrDefault(t => pattern.IsMatch(t));
            if (hit != null)
            {
                BodyGuess = label;
                BodyReason = hit;
                return;
            }
        }
        var body = Parts.FirstOrDefault(p => p.Kind == PartKind.Body);
        if (body is { Modded: > 0 })
        {
            BodyGuess = "Corpo modificado";
            BodyReason = "Os arquivos do corpo vêm de um mod, mas os nomes não dizem qual.";
        }
        else
        {
            BodyGuess = "Corpo original do jogo";
            BodyReason = body == null ? "Nenhum arquivo do corpo apareceu (pode estar coberto pela roupa)." : "Nenhum arquivo do corpo foi substituído.";
        }
    }
}
