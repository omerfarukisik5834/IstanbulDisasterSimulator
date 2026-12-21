namespace IstanbulDisasterSimulator.DataStructures.Trie;

public sealed class LocationTrie
{
    private sealed class TrieNode
    {
        public Dictionary<char, TrieNode> Children { get; } = new();
        public List<string> Values { get; } = new();
    }

    private readonly TrieNode _root = new();

    public void Clear() { _root.Children.Clear(); _root.Values.Clear(); }

    public void Insert(string key, string displayLabel)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        var cur = _root;
        foreach (char ch in key.Trim().ToLowerInvariant())
        {
            if (!cur.Children.TryGetValue(ch, out var next))
            {
                next = new TrieNode();
                cur.Children[ch] = next;
            }
            cur = next;
        }
        if (!cur.Values.Contains(displayLabel)) cur.Values.Add(displayLabel);
    }

    public bool SearchExact(string key)
    {
        var node = Traverse(key);
        return node is not null && node.Values.Count > 0;
    }

    public List<string> PrefixSearch(string prefix, int limit = 10)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(prefix)) return results;
        var node = Traverse(prefix);
        if (node is null) return results;
        Collect(node, results, limit);
        return results;
    }

    private TrieNode? Traverse(string text)
    {
        var cur = _root;
        foreach (char ch in text.Trim().ToLowerInvariant())
        {
            if (!cur.Children.TryGetValue(ch, out var next)) return null;
            cur = next;
        }
        return cur;
    }

    private static void Collect(TrieNode node, List<string> results, int limit)
    {
        foreach (var v in node.Values)
        {
            if (results.Count >= limit) return;
            results.Add(v);
        }
        foreach (var child in node.Children.Values)
        {
            if (results.Count >= limit) return;
            Collect(child, results, limit);
        }
    }
}
