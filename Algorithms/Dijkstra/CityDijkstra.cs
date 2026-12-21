using IstanbulDisasterSimulator.DataStructures.Graph;
using IstanbulDisasterSimulator.DataStructures.PriorityQueue;

namespace IstanbulDisasterSimulator.Algorithms.Dijkstra;

public sealed class CityRoute
{
    public bool Found { get; init; }
    public double DistanceMeters { get; init; }
    public List<int> NodePath { get; init; } = new();
    public List<int> EdgePath { get; init; } = new();
    public List<double[]> Polyline { get; init; } = new();   // [lat,lon] – harita çizgisi (OSM yol geometrisi)
}

/// Heap tabanlı Dijkstra. Zaman: O((V+E) log V). Kapalı kenarlar graf katmanında elenir.
public sealed class CityDijkstra
{
    private readonly CityGraph _g;
    private readonly BinaryMinHeap _heap = new();
    private double[] _dist; private int[] _prevNode, _prevEdge;

    public CityDijkstra(CityGraph g) { _g = g; _dist = new double[g.NodeCount]; _prevNode = new int[g.NodeCount]; _prevEdge = new int[g.NodeCount]; }

    /// start'tan tüm düğümlere (veya tüm hedefler bulunana dek) en kısa mesafe. Birden çok hedef tek koşuda çözülür.
    public void Run(int start, ISet<int>? targets = null)
    {
        Array.Fill(_dist, double.PositiveInfinity); Array.Fill(_prevNode, -1); Array.Fill(_prevEdge, -1);
        _heap.Clear(); _dist[start] = 0; _heap.Push(0, start);
        int remaining = targets?.Count ?? -1;
        var seen = targets != null ? new HashSet<int>() : null;
        while (_heap.Count > 0)
        {
            var (d, u) = _heap.Pop();
            if (d > _dist[u]) continue;                              // eski kayıt
            if (seen != null && targets!.Contains(u) && seen.Add(u) && --remaining == 0) break;
            foreach (var (edge, v) in _g.OpenArcs(u))
            {
                double nd = d + _g.EdgeLen[edge];
                if (nd < _dist[v]) { _dist[v] = nd; _prevNode[v] = u; _prevEdge[v] = edge; _heap.Push(nd, v); }
            }
        }
    }

    public double DistanceTo(int node) => _dist[node];

    public CityRoute BuildRoute(int goal)
    {
        if (double.IsPositiveInfinity(_dist[goal])) return new CityRoute { Found = false };
        var nodes = new List<int>(); var edges = new List<int>();
        for (int n = goal; n != -1; n = _prevNode[n]) { nodes.Add(n); if (_prevEdge[n] != -1) edges.Add(_prevEdge[n]); }
        nodes.Reverse(); edges.Reverse();
        var line = new List<double[]>();
        for (int i = 0; i < edges.Count; i++)
        {
            int e = edges[i]; var geo = _g.EdgeGeom[e];
            bool forward = _g.EdgeFrom[e] == nodes[i];
            int pts = geo.Length / 2;
            for (int k = 0; k < pts; k++)
            {
                int p = forward ? k : pts - 1 - k;
                if (i > 0 && k == 0) continue;                       // ortak düğümü tekrarlama
                line.Add(new[] { geo[2 * p] / 1e7, geo[2 * p + 1] / 1e7 });
            }
        }
        return new CityRoute { Found = true, DistanceMeters = _dist[goal], NodePath = nodes, EdgePath = edges, Polyline = line };
    }
}
