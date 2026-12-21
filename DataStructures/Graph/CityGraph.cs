using System.IO.Compression;
using System.Text;

namespace IstanbulDisasterSimulator.DataStructures.Graph;

/// OSM'den üretilmiş şehir yol grafı. Adjacency List, dizilerle (bağlı liste: head/next) tutulur.
/// Düğümler int indeks, kenarlar int indeks; kapalı yol = kenar bayrağı (O(1)).
public sealed class CityGraph
{
    public int NodeCount { get; private set; }
    public int EdgeCount { get; private set; }
    public double[] Lat = Array.Empty<double>(), Lon = Array.Empty<double>();
    public long[] OsmNodeId = Array.Empty<long>();

    // Kenarlar (From -> To yönünde tanımlı; OneWay=false ise ters yön de kullanılır)
    public int[] EdgeFrom = Array.Empty<int>(), EdgeTo = Array.Empty<int>();
    public float[] EdgeLen = Array.Empty<float>();            // metre
    public bool[] EdgeOneWay = Array.Empty<bool>(), EdgeClosed = Array.Empty<bool>();
    public string[] EdgeName = Array.Empty<string>(), EdgeType = Array.Empty<string>();
    public int[][] EdgeGeom = Array.Empty<int[]>();            // [lat1,lon1,lat2,lon2,...] (x1e7)

    // Adjacency list: her düğüm için "ark" zinciri
    private int[] _head = Array.Empty<int>(), _next = Array.Empty<int>(), _arcEdge = Array.Empty<int>(), _arcTarget = Array.Empty<int>();
    private int _arcCount;

    public int ClosedEdgeCount { get; private set; }

    public static CityGraph Load(string path)
    {
        using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var br = new BinaryReader(new BufferedStream(gz, 1 << 20), Encoding.UTF8);
        if (br.ReadInt32() != 0x49444731) throw new InvalidDataException("Geçersiz graf dosyası.");
        var g = new CityGraph();
        int n = br.ReadInt32();
        g.NodeCount = n; g.Lat = new double[n]; g.Lon = new double[n]; g.OsmNodeId = new long[n];
        for (int i = 0; i < n; i++) { g.OsmNodeId[i] = br.ReadInt64(); g.Lat[i] = br.ReadInt32() / 1e7; g.Lon[i] = br.ReadInt32() / 1e7; }
        int m = br.ReadInt32();
        g.EdgeCount = m;
        g.EdgeFrom = new int[m]; g.EdgeTo = new int[m]; g.EdgeLen = new float[m]; g.EdgeOneWay = new bool[m]; g.EdgeClosed = new bool[m];
        g.EdgeName = new string[m]; g.EdgeType = new string[m]; g.EdgeGeom = new int[m][];
        for (int e = 0; e < m; e++)
        {
            int roadId = br.ReadInt32();
            if (roadId != e + 1) throw new InvalidDataException("Kenar numaraları ardışık değil.");
            g.EdgeFrom[e] = br.ReadInt32(); g.EdgeTo[e] = br.ReadInt32(); g.EdgeLen[e] = br.ReadSingle();
            g.EdgeOneWay[e] = br.ReadBoolean(); g.EdgeType[e] = br.ReadString(); g.EdgeName[e] = br.ReadString();
            int c = br.ReadUInt16(); var pts = new int[c * 2];
            for (int j = 0; j < pts.Length; j++) pts[j] = br.ReadInt32();
            g.EdgeGeom[e] = pts;
        }
        g.BuildAdjacency();
        g.BuildGrid();
        return g;
    }

    private void BuildAdjacency()
    {
        _head = new int[NodeCount]; Array.Fill(_head, -1);
        int arcs = 0; for (int e = 0; e < EdgeCount; e++) arcs += EdgeOneWay[e] ? 1 : 2;
        _next = new int[arcs]; _arcEdge = new int[arcs]; _arcTarget = new int[arcs];
        void Add(int from, int to, int edge) { int a = _arcCount++; _arcEdge[a] = edge; _arcTarget[a] = to; _next[a] = _head[from]; _head[from] = a; }
        for (int e = 0; e < EdgeCount; e++) { Add(EdgeFrom[e], EdgeTo[e], e); if (!EdgeOneWay[e]) Add(EdgeTo[e], EdgeFrom[e], e); }
    }

    /// Düğümün çıkış arklarını gezer. Kapalı yollar burada ATLANIR: Dijkstra/BFS kapalı yolu hiç görmez.
    public IEnumerable<(int edge, int target)> OpenArcs(int node)
    {
        for (int a = _head[node]; a != -1; a = _next[a])
            if (!EdgeClosed[_arcEdge[a]]) yield return (_arcEdge[a], _arcTarget[a]);
    }

    public bool SetEdgeClosed(int edge, bool closed)
    {
        if (edge < 0 || edge >= EdgeCount) return false;
        if (EdgeClosed[edge] != closed) { EdgeClosed[edge] = closed; ClosedEdgeCount += closed ? 1 : -1; }
        return true;
    }

    // ---- En yakın düğüm: ızgara (grid) indeksi ----
    private const double Cell = 0.01;
    private Dictionary<long, List<int>> _grid = new();
    private static long Key(int cy, int cx) => ((long)cy << 32) ^ (uint)cx;
    private void BuildGrid()
    {
        _grid = new Dictionary<long, List<int>>();
        for (int i = 0; i < NodeCount; i++)
        {
            long k = Key((int)Math.Floor(Lat[i] / Cell), (int)Math.Floor(Lon[i] / Cell));
            if (!_grid.TryGetValue(k, out var l)) _grid[k] = l = new List<int>();
            l.Add(i);
        }
    }

    public int NearestNode(double lat, double lon, double maxMeters = 5000)
    {
        int cy = (int)Math.Floor(lat / Cell), cx = (int)Math.Floor(lon / Cell);
        int best = -1; double bestD = double.MaxValue;
        for (int ring = 0; ring <= 40; ring++)
        {
            for (int dy = -ring; dy <= ring; dy++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Math.Max(Math.Abs(dy), Math.Abs(dx)) != ring) continue;
                    if (!_grid.TryGetValue(Key(cy + dy, cx + dx), out var l)) continue;
                    foreach (int i in l) { double d = Meters(lat, lon, Lat[i], Lon[i]); if (d < bestD) { bestD = d; best = i; } }
                }
            if (best >= 0 && bestD <= ring * Cell * 111000 * 0.7) break;   // daha dış halka daha yakın olamaz
        }
        return best >= 0 && bestD <= maxMeters ? best : -1;
    }

    public static double Meters(double la1, double lo1, double la2, double lo2)
    {
        double dy = (la2 - la1) * 111320.0, dx = (lo2 - lo1) * 111320.0 * Math.Cos(la1 * Math.PI / 180);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// Tıklanan noktaya en yakın yol (kenar) – yol kapatma için. Her kenarın geometri noktalarına bakar.
    public int NearestEdge(double lat, double lon, double maxMeters = 150)
    {
        int node = NearestNode(lat, lon, maxMeters * 20);
        if (node < 0) return -1;
        int best = -1; double bestD = maxMeters;
        var cand = new HashSet<int>();
        // aday kenarlar: yakın düğümlerin kenarları (çevre halkadaki düğümler dahil)
        int cy = (int)Math.Floor(lat / Cell), cx = (int)Math.Floor(lon / Cell);
        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            if (_grid.TryGetValue(Key(cy + dy, cx + dx), out var l))
                foreach (int n in l) for (int a = _head[n]; a != -1; a = _next[a]) cand.Add(_arcEdge[a]);
        foreach (int e in cand)
        {
            var g = EdgeGeom[e];
            for (int i = 0; i + 3 < g.Length; i += 2)
            {
                double d = PointToSegment(lat, lon, g[i] / 1e7, g[i + 1] / 1e7, g[i + 2] / 1e7, g[i + 3] / 1e7);
                if (d < bestD) { bestD = d; best = e; }
            }
        }
        return best;
    }

    private static double PointToSegment(double pLat, double pLon, double aLat, double aLon, double bLat, double bLon)
    {
        double ls = 111320.0 * Math.Cos(pLat * Math.PI / 180);
        double ax = (aLon - pLon) * ls, ay = (aLat - pLat) * 111320.0, bx = (bLon - pLon) * ls, by = (bLat - pLat) * 111320.0;
        double dx = bx - ax, dy = by - ay, len = dx * dx + dy * dy;
        double t = len > 0 ? Math.Clamp(-(ax * dx + ay * dy) / len, 0, 1) : 0;
        double cx = ax + t * dx, cy = ay + t * dy;
        return Math.Sqrt(cx * cx + cy * cy);
    }

    /// Merkezi (lat,lon), yarıçapı radiusMeters olan dairenin yol geometrisiyle kesiştiği kenarlar.
    public List<int> EdgesInCircle(double lat, double lon, double radiusMeters)
    {
        var res = new List<int>();
        double dLat = radiusMeters / 111320.0 + 0.002;
        double dLon = radiusMeters / (111320.0 * Math.Cos(lat * Math.PI / 180)) + 0.002;
        for (int e = 0; e < EdgeCount; e++)
        {
            var g = EdgeGeom[e];
            for (int i = 0; i + 3 < g.Length; i += 2)
            {
                double aLat = g[i] / 1e7, aLon = g[i + 1] / 1e7;
                if (Math.Abs(aLat - lat) > dLat + 0.01 || Math.Abs(aLon - lon) > dLon + 0.01) continue;   // hızlı eleme
                if (PointToSegment(lat, lon, aLat, aLon, g[i + 2] / 1e7, g[i + 3] / 1e7) <= radiusMeters) { res.Add(e); break; }
            }
        }
        return res;
    }

    public List<double[]> EdgePolyline(int e)
    {
        var g = EdgeGeom[e]; var l = new List<double[]>(g.Length / 2);
        for (int i = 0; i + 1 < g.Length; i += 2) l.Add(new[] { g[i] / 1e7, g[i + 1] / 1e7 });
        return l;
    }
}
