using System;
using System.Collections.Generic;

namespace XicarusPrinter;

static class PaintOwner
{
    internal readonly record struct Hit(int Item, int Row, int Renderer, int Slot);

    // The item a renderer belongs to: the nearest mounted part above it, or the model's own item.
    internal static string Find<T>(T node, Func<T, bool> top, Func<T, T> up, Func<T, string> mounted, string root)
        where T : class
    {
        for (; node != null && !top(node); node = up(node))
            if (mounted(node)is string id)
                return id;
        return root;
    }

    // Which material slots each painted item may color. A slot goes to its own item only, and only once.
    internal static List<Hit> Plan(
        IReadOnlyList<(string id, List<(string tex, string stem)> rows)> items,
        string[] owners,
        Func<int, string[]> textures)
    {
        var hits = new List<Hit>();
        var read = new string[owners.Length][];
        for (var i = 0; i < items.Count; i++)
        {
            var taken = new HashSet<(int, int)>();
            for (var k = 0; k < items[i].rows.Count; k++)
                for (var r = 0; r < owners.Length; r++)
                {
                    if (owners[r] != items[i].id)
                        continue;
                    var names = read[r] ??= textures(r);
                    for (var s = 0; s < names.Length; s++)
                        if (names[s] != null && names[s] == items[i].rows[k].tex && taken.Add((r, s)))
                            hits.Add(new Hit(i, k, r, s));
                }
        }

        return hits;
    }

    // What a model's colors add to its picture's key. The position counts printed parts, so the same color on another part of
    // the gun is another picture. 0: nothing painted.
    internal static int Key(IEnumerable<(bool printed, string spools)> parts)
    {
        var h = 0;
        var part = 0;
        foreach (var(printed, spools)in parts)
        {
            if (printed)
                part++;
            if (spools != null)
                h = (h * 31 + part) * 31 + spools.GetHashCode();
        }

        return h;
    }
}

// Copies of an item have ids of their own. Each is known by the item it was made from, and a copy of a copy leads back over
// every step. Colors are never kept here, so a later change reaches the copies too.
sealed class PaintCopies
{
    // Far more than the game shows at once. Beyond that the half not made or asked for the longest goes.
    internal readonly int Most;
    readonly Dictionary<string, (string from, long used)> of = new();
    readonly object gate = new();
    long clock;

    internal PaintCopies(int most = 65536) => Most = most;
    internal int Count
    {
        get
        {
            lock (gate)
                return of.Count;
        }
    }

    internal void Add(string original, string copy)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(copy) || original == copy)
            return;
        lock (gate)
        {
            if (of.Count >= Most)
            {
                var old = new List<long>(of.Count);
                foreach (var entry in of.Values)
                    old.Add(entry.used);
                old.Sort();
                var limit = old[old.Count / 2];
                var gone = new List<string>();
                foreach (var pair in of)
                    if (pair.Value.used <= limit)
                        gone.Add(pair.Key);
                foreach (var k in gone)
                    of.Remove(k);
            }

            of[copy] = (original, ++clock);
        }
    }

    // The item itself or the nearest one it was copied from that the test accepts.
    internal string Source(string id, Func<string, bool> accepts)
    {
        lock (gate)
            for (var step = 0; id != null && step < 64; step++)
            {
                if (accepts(id))
                    return id;
                if (!of.TryGetValue(id, out var entry))
                    return null;
                of[id] = (entry.from, ++clock);
                id = entry.from;
            }

        return null;
    }
}

// The game copies an item part by part: it reads the original's properties and right after that, with nothing between the two
// calls, makes the new item from them. The two calls together say which part became which.
sealed class PaintPair
{
    string id, template;
    IntPtr properties;
    long at;

    internal void Read(string original, string tpl, IntPtr read, long now)
        => (id, template, properties, at) = (original, tpl, read, now);

    // -> the original of the item made now, or null. An item without properties has none to compare, so the time decides.
    internal string Made(string tpl, IntPtr from, long now, long most)
    {
        var text = id;
        id = null;
        return text != null && tpl == template && from == properties && (from != IntPtr.Zero || now - at <= most) ? text : null;
    }

    internal bool Waiting => id != null;
}
