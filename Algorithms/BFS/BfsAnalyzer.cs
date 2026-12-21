using IstanbulDisasterSimulator.DataStructures.Graph;
using IstanbulDisasterSimulator.DataStructures.Queues;

namespace IstanbulDisasterSimulator.Algorithms.BFS;

public static class BfsAnalyzer
{
    /// Şehir grafı üzerinde BFS (kendi Queue yapımızla).
    /// Dönüş: her düğüm için başlangıçtan kenar sayısı cinsinden uzaklık, açık yollarla erişilemezse -1.
    /// Kapalı yollar OpenArcs içinde elendiği için BFS onları hiç görmez. Zaman O(V+E), alan O(V).
    public static int[] ComputeHops(CityGraph g, int start)
    {
        var hops = new int[g.NodeCount];
        Array.Fill(hops, -1);
        if (start < 0 || start >= g.NodeCount) return hops;
        var q = new RequestQueue<int>();
        hops[start] = 0;
        q.Enqueue(start);
        while (q.TryDequeue(out int u))
            foreach (var (_, v) in g.OpenArcs(u))
                if (hops[v] < 0) { hops[v] = hops[u] + 1; q.Enqueue(v); }
        return hops;
    }
}
