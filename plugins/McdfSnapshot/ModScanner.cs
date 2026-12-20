namespace McdfSnapshot;

/// <summary>
/// Sabe quantos arquivos de mod cada jogador próximo está usando, para o filtro "Com mods".
/// Pergunta ao Penumbra aos poucos (alguns jogadores por quadro) e guarda o resultado por alguns segundos.
/// </summary>
internal sealed class ModScanner(Ipc ipc)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(4);
    private const int PerFrame = 2;

    private readonly Dictionary<ushort, (nint Address, int Count, DateTime At)> cache = new();
    private readonly Queue<(ushort Index, nint Address)> queue = new();
    private readonly HashSet<ushort> queued = new();

    /// <summary>Número de arquivos de mod, ou null se ainda não sabe.</summary>
    public int? Count(ushort index, nint address)
    {
        if (cache.TryGetValue(index, out var c) && c.Address == address)
        {
            if (DateTime.UtcNow - c.At > Ttl)
                Enqueue(index, address);
            return c.Count;
        }
        Enqueue(index, address);
        return null;
    }

    /// <summary>Chamado uma vez por quadro, na thread do jogo.</summary>
    public void Tick()
    {
        if (queue.Count == 0 || !ipc.PenumbraAvailable)
            return;
        for (var i = 0; i < PerFrame && queue.Count > 0; i++)
        {
            var (index, address) = queue.Dequeue();
            queued.Remove(index);
            try
            {
                var paths = ipc.GetResourcePaths(index);
                var count = paths == null ? 0 : paths.Count(kv => Path.IsPathRooted(kv.Key) && kv.Value.Any(g => !string.Equals(g, kv.Key, StringComparison.OrdinalIgnoreCase)));
                cache[index] = (address, count, DateTime.UtcNow);
            }
            catch (Exception)
            {
                cache[index] = (address, 0, DateTime.UtcNow);
            }
        }
    }

    private void Enqueue(ushort index, nint address)
    {
        if (queued.Add(index))
            queue.Enqueue((index, address));
    }
}
