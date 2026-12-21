using System.Text.Json;
using IstanbulDisasterSimulator.Algorithms.BFS;
using IstanbulDisasterSimulator.Algorithms.Dijkstra;
using IstanbulDisasterSimulator.Algorithms.Searching;
using IstanbulDisasterSimulator.Algorithms.Sorting;
using IstanbulDisasterSimulator.DataStructures.Graph;
using IstanbulDisasterSimulator.DataStructures.PriorityQueue;
using IstanbulDisasterSimulator.DataStructures.Queues;
using IstanbulDisasterSimulator.DataStructures.Stack;
using IstanbulDisasterSimulator.DataStructures.Trees;
using IstanbulDisasterSimulator.DataStructures.Trie;
using IstanbulDisasterSimulator.Models;

namespace IstanbulDisasterSimulator.Services;

public sealed class DisasterSimulationService
{
    private readonly string _dataDir;
    private readonly object _lock = new();
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private CityGraph _city = null!;
    private CityDijkstra _dij = null!;
    private readonly AvlTree<Hospital> _hospitalAvl = new();
    private readonly LocationTrie _locationTrie = new();
    private readonly EmergencyPriorityQueue _priorityQueue = new();
    private readonly RequestQueue<HelpRequest> _creationOrderQueue = new();
    private readonly ActionStack<UndoRecord> _undoStack = new();

    private List<HelpRequest> _requests = new();
    private List<Ambulance> _ambulances = new();
    private List<ClosedZone> _closedZones = new();

    private readonly List<string> _dataWarnings = new();

    public DisasterSimulationService(IWebHostEnvironment env) : this(Path.Combine(env.ContentRootPath, "Data"), true) { }

    private DisasterSimulationService(string dataDir, bool _)
    {
        _dataDir = dataDir;
        Directory.CreateDirectory(_dataDir);
        LoadOrInitialize();
    }

    /// Belirli bir veri klasörüyle servis oluşturur (testler için).
    public static DisasterSimulationService FromDirectory(string dataDir) => new(dataDir, true);

    public IReadOnlyList<string> DataWarnings { get { lock (_lock) return _dataWarnings.ToList(); } }

    private void LoadOrInitialize()
    {
        string graphPath = Path.Combine(_dataDir, "istanbul-graph.bin");
        if (!File.Exists(graphPath))
            throw new FileNotFoundException("Yol grafı bulunamadı. GraphBuilder ile üretilen istanbul-graph.bin dosyası Backend/Data klasörüne konmalıdır.", graphPath);
        _city = CityGraph.Load(graphPath);
        _dij = new CityDijkstra(_city);

        var initial = LoadInitialScenario();
        var hospitals = LoadValidated("hospitals.json", ValidateHospitals, initial.Hospitals);
        _ambulances = LoadValidated("ambulances.json", ValidateAmbulances, initial.Ambulances);
        _requests = LoadValidated("requests.json", ValidateRequests, initial.Requests);
        _closedZones = LoadValidated("closedZones.json", _ => new List<string>(), new List<ClosedZone>());

        RebuildStructures(hospitals, _ambulances, _requests);
        var closedRoads = LoadValidated("closedRoads.json", _ => new List<string>(), new List<int>());
        foreach (int e in closedRoads)
        {
            if (e < 0 || e >= _city.EdgeCount) { Warn($"closedRoads.json içinde geçersiz yol numarası yok sayıldı: {e}"); continue; }
            _city.SetEdgeClosed(e, true);
        }
        PersistAll();
    }

    private void Warn(string message)
    {
        _dataWarnings.Add(message);
        Console.WriteLine("[VERİ UYARISI] " + message);
    }

    /// Dosya yoksa (ilk çalıştırma) sessizce başlangıç verisi; varsa ama bozuk/geçersizse UYARI üretip başlangıç verisine döner.
    private T LoadValidated<T>(string fileName, Func<T, List<string>> validate, T fallback) where T : class
    {
        string path = Path.Combine(_dataDir, fileName);
        if (!File.Exists(path)) return fallback;
        try
        {
            string raw = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(raw)) { Warn($"{fileName} boş; başlangıç verisi kullanıldı."); return fallback; }
            var value = JsonSerializer.Deserialize<T>(raw, JsonOpts);
            if (value is null) { Warn($"{fileName} okunamadı; başlangıç verisi kullanıldı."); return fallback; }
            var errors = validate(value);
            if (errors.Count > 0)
            {
                Warn($"{fileName} geçersiz veri içeriyor ({errors.Count} sorun), başlangıç verisi kullanıldı. İlk sorun: {errors[0]}");
                return fallback;
            }
            return value;
        }
        catch (JsonException ex) { Warn($"{fileName} bozuk JSON ({ex.Message}); başlangıç verisi kullanıldı."); return fallback; }
        catch (IOException ex) { Warn($"{fileName} okunamadı ({ex.Message}); başlangıç verisi kullanıldı."); return fallback; }
    }

    private ScenarioSnapshot LoadInitialScenario()
    {
        string path = Path.Combine(_dataDir, "initialScenario.json");
        if (!File.Exists(path)) { Warn("initialScenario.json bulunamadı; yerleşik küçük örnek senaryo kullanıldı."); return CreateFallbackScenario(); }
        try
        {
            var snap = JsonSerializer.Deserialize<ScenarioSnapshot>(File.ReadAllText(path), JsonOpts);
            if (snap is null) throw new JsonException("boş içerik");
            var errors = ValidateHospitals(snap.Hospitals).Concat(ValidateAmbulances(snap.Ambulances)).Concat(ValidateRequests(snap.Requests)).ToList();
            if (errors.Count > 0) throw new JsonException(errors[0]);
            return snap;
        }
        catch (JsonException ex) { Warn($"initialScenario.json geçersiz ({ex.Message}); yerleşik küçük örnek senaryo kullanıldı."); return CreateFallbackScenario(); }
    }

    private static bool ValidCoord(double lat, double lng) => lat is >= -90 and <= 90 && lng is >= -180 and <= 180;

    private static List<string> ValidateHospitals(List<Hospital> list)
    {
        var errors = new List<string>(); var ids = new HashSet<int>();
        if (list.Count == 0) errors.Add("hastane listesi boş");
        foreach (var h in list)
        {
            if (h.Id <= 0 || !ids.Add(h.Id)) errors.Add($"hastane #{h.Id}: kimlik geçersiz veya tekrar ediyor");
            if (string.IsNullOrWhiteSpace(h.Name)) errors.Add($"hastane #{h.Id}: ad boş");
            if (h.TotalCapacity < 0 || h.OccupiedBeds < 0 || h.OccupiedBeds > h.TotalCapacity) errors.Add($"hastane #{h.Id}: kapasite/dolu yatak tutarsız");
            if (!ValidCoord(h.Lat, h.Lng)) errors.Add($"hastane #{h.Id}: koordinat geçersiz");
        }
        return errors;
    }

    private static List<string> ValidateAmbulances(List<Ambulance> list)
    {
        var errors = new List<string>(); var ids = new HashSet<int>();
        foreach (var a in list)
        {
            if (a.Id <= 0 || !ids.Add(a.Id)) errors.Add($"ambulans #{a.Id}: kimlik geçersiz veya tekrar ediyor");
            if (string.IsNullOrWhiteSpace(a.Code)) errors.Add($"ambulans #{a.Id}: kod boş");
            if (!ValidCoord(a.Lat, a.Lng)) errors.Add($"ambulans #{a.Id}: koordinat geçersiz");
        }
        return errors;
    }

    private static List<string> ValidateRequests(List<HelpRequest> list)
    {
        var errors = new List<string>(); var ids = new HashSet<int>();
        foreach (var r in list)
        {
            if (r.Id <= 0 || !ids.Add(r.Id)) errors.Add($"talep #{r.Id}: kimlik geçersiz veya tekrar ediyor");
            if (string.IsNullOrWhiteSpace(r.FirstName) || string.IsNullOrWhiteSpace(r.LastName) || string.IsNullOrWhiteSpace(r.Description)) errors.Add($"talep #{r.Id}: ad, soyad veya açıklama boş");
            if (!ValidCoord(r.Lat, r.Lng)) errors.Add($"talep #{r.Id}: koordinat geçersiz");
            if (!Enum.IsDefined(r.Urgency) || !Enum.IsDefined(r.Status)) errors.Add($"talep #{r.Id}: aciliyet veya durum geçersiz");
        }
        return errors;
    }

    private string NearestNodeId(double lat, double lng)
    {
        int n = _city.NearestNode(lat, lng);
        return n < 0 ? string.Empty : n.ToString();
    }
    private static int NodeIdx(string id) => int.TryParse(id, out int n) ? n : -1;
    private bool TryEdge(string id, out int e) => int.TryParse(id, out e) && e >= 0 && e < _city.EdgeCount;
    private bool EdgeIsClosed(string id) => TryEdge(id, out int e) && _city.EdgeClosed[e];
    private void SetEdge(string id, bool closed) { if (TryEdge(id, out int e)) _city.SetEdgeClosed(e, closed); }

    private static RouteResult ToRouteResult(CityRoute r) => new()
    {
        Found = r.Found,
        Message = r.Found ? "Rota hesaplandı." : "Bu iki nokta arasında açık yollar üzerinden rota bulunamadı.",
        TotalDistanceKm = Math.Round(r.DistanceMeters / 1000.0, 2),
        NodeIds = r.NodePath.Select(i => i.ToString()).ToList(),
        RoadIds = r.EdgePath.Select(i => i.ToString()).ToList(),
        Coordinates = r.Polyline
    };

    private void RebuildStructures(List<Hospital> hospitals, List<Ambulance> ambulances, List<HelpRequest> requests)
    {
        _hospitalAvl.Clear(); _locationTrie.Clear(); _priorityQueue.Clear(); _creationOrderQueue.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int e = 0; e < _city.EdgeCount; e++)
        {
            string name = _city.EdgeName[e];
            if (name.Length > 0 && seen.Add(name)) _locationTrie.Insert(name, name);
        }
        foreach (var h in hospitals)
        {
            h.NodeId = NearestNodeId(h.Lat, h.Lng);
            _hospitalAvl.Insert(h.Id, h);
            _locationTrie.Insert(h.Name, $"{h.Name} [Hastane #{h.Id}]");
        }
        foreach (var a in ambulances) a.NodeId = NearestNodeId(a.Lat, a.Lng);
        _ambulances = ambulances;
        _requests = requests.OrderBy(r => r.CreatedAtUtc).ToList();
        foreach (var req in _requests)
        {
            req.NearestNodeId = NearestNodeId(req.Lat, req.Lng);
            _creationOrderQueue.Enqueue(req);
            if (req.Status == RequestStatus.Waiting) _priorityQueue.Insert(req);
        }
    }

    public object GetOverview()
    {
        lock (_lock)
        {
            var hospitals = _hospitalAvl.InOrderValues();
            return new
            {
                totalHospitals = hospitals.Count,
                openHospitals = hospitals.Count(h => h.IsOpen),
                closedHospitals = hospitals.Count(h => !h.IsOpen),
                totalAmbulances = _ambulances.Count,
                availableAmbulances = _ambulances.Count(a => a.IsAvailable),
                busyAmbulances = _ambulances.Count(a => !a.IsAvailable),
                totalRequests = _requests.Count,
                waitingRequests = _requests.Count(r => r.Status == RequestStatus.Waiting),
                completedRequests = _requests.Count(r => r.Status == RequestStatus.Completed),
                closedRoads = _city.ClosedEdgeCount,
                closedZones = _closedZones.Count,
                undoCount = _undoStack.Count,
                dataWarnings = _dataWarnings.ToList()
            };
        }
    }

    public object GetMapState()
    {
        lock (_lock)
        {
            return new
            {
                closedRoads = ClosedRoadsOutsideZones(),
                closedZones = _closedZones,
                hospitals = _hospitalAvl.InOrderValues(),
                ambulances = _ambulances,
                requests = MergeSortService.SortByUrgencyAndTime(_requests),
                priorityQueue = _priorityQueue.SnapshotOrdered(),
                fifoQueue = _creationOrderQueue.ToList()
            };
        }
    }

    private List<object> ClosedRoadsOutsideZones()
    {
        var inZone = new HashSet<string>(_closedZones.SelectMany(z => z.AffectedEdgeIds));
        var list = new List<object>();
        for (int e = 0; e < _city.EdgeCount; e++)
            if (_city.EdgeClosed[e] && !inZone.Contains(e.ToString()))
                list.Add(new { id = e.ToString(), name = _city.EdgeName[e], coordinates = _city.EdgePolyline(e) });
        return list;
    }

    public List<ClosedZone> GetClosedZones()
    {
        lock (_lock) return _closedZones.ToList();
    }

    public ClosedZone AddClosedZone(ClosedZoneCreateRequest dto)
    {
        lock (_lock)
        {
            double radius = Math.Max(20, dto.RadiusMeters);
            var affectedEdges = _city.EdgesInCircle(dto.CenterLat, dto.CenterLng, radius).Select(i => i.ToString()).ToList();

            var prevStates = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var edgeId in affectedEdges) prevStates[edgeId] = EdgeIsClosed(edgeId);

            var zone = new ClosedZone
            {
                Id = $"Z-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                CenterLat = dto.CenterLat,
                CenterLng = dto.CenterLng,
                RadiusMeters = radius,
                AffectedEdgeIds = affectedEdges,
                RoadGeometries = affectedEdges.Select(id => _city.EdgePolyline(int.Parse(id))).ToList(),
                CreatedAtUtc = DateTime.UtcNow
            };

            _closedZones.Add(zone);
            foreach (var edgeId in affectedEdges)
            {
                SetEdge(edgeId, true);
            }

            _undoStack.Push(new UndoRecord
            {
                ActionType = "ZONE_CLOSE",
                ZoneId = zone.Id,
                ZoneSnapshot = zone,
                PreviousEdgeStates = prevStates
            });

            PersistClosedZones();
            PersistRoads();
            return zone;
        }
    }

    public bool RemoveClosedZone(string zoneId)
    {
        lock (_lock)
        {
            var zone = _closedZones.FirstOrDefault(z => z.Id == zoneId);
            if (zone is null) return false;

            var prevStates = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var edgeId in zone.AffectedEdgeIds) prevStates[edgeId] = EdgeIsClosed(edgeId);

            _closedZones.Remove(zone);

            var stillClosed = new HashSet<string>(_closedZones.SelectMany(z => z.AffectedEdgeIds), StringComparer.Ordinal);
            foreach (var edgeId in zone.AffectedEdgeIds)
            {
                if (!stillClosed.Contains(edgeId))
                    SetEdge(edgeId, false);
            }

            _undoStack.Push(new UndoRecord
            {
                ActionType = "ZONE_OPEN",
                ZoneId = zone.Id,
                ZoneSnapshot = zone,
                PreviousEdgeStates = prevStates
            });

            PersistClosedZones();
            PersistRoads();
            return true;
        }
    }

    public List<string> SearchLocations(string prefix) { lock (_lock) return _locationTrie.PrefixSearch(prefix); }

    public List<HospitalDetailDto> SearchHospitalDetails(string prefix, double? originLat = null, double? originLng = null)
    {
        lock (_lock)
        {
            string q = (prefix ?? string.Empty).Trim();
            var trieMatches = _locationTrie.PrefixSearch(q);
            var hospitals = _hospitalAvl.InOrderValues();

            var matched = string.IsNullOrEmpty(q)
                ? hospitals
                : hospitals.Where(h =>
                    h.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    h.Address.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    trieMatches.Any(m =>
                        m.Contains(h.Name, StringComparison.OrdinalIgnoreCase) ||
                        m.Contains($"#{h.Id}", StringComparison.OrdinalIgnoreCase)))
                  .ToList();

            int originNode = (originLat.HasValue && originLng.HasValue) ? _city.NearestNode(originLat.Value, originLng.Value) : -1;
            if (originNode >= 0)
                _dij.Run(originNode, matched.Select(h => NodeIdx(h.NodeId)).Where(n => n >= 0).ToHashSet());

            var results = new List<HospitalDetailDto>();
            foreach (var h in matched)
            {
                double occupancyRate = h.TotalCapacity > 0
                    ? Math.Round((double)h.OccupiedBeds / h.TotalCapacity * 100, 1)
                    : 0;

                double? straightKm = (originLat.HasValue && originLng.HasValue)
                    ? Math.Round(HaversineKm(originLat.Value, originLng.Value, h.Lat, h.Lng), 2)
                    : null;

                double? routeKm = null;
                bool reachable = false;
                List<double[]>? routeCoords = null;

                if (originNode >= 0 && NodeIdx(h.NodeId) >= 0)
                {
                    var route = ToRouteResult(_dij.BuildRoute(NodeIdx(h.NodeId)));
                    if (route.Found)
                    {
                        reachable = true;
                        routeKm = Math.Round(route.TotalDistanceKm, 2);
                        routeCoords = route.Coordinates;
                    }
                }

                results.Add(new HospitalDetailDto
                {
                    Id = h.Id,
                    Name = h.Name,
                    Address = h.Address,
                    NodeId = h.NodeId,
                    Lat = h.Lat,
                    Lng = h.Lng,
                    IsOpen = h.IsOpen,
                    TotalCapacity = h.TotalCapacity,
                    OccupiedBeds = h.OccupiedBeds,
                    FreeBeds = h.FreeBeds,
                    OccupancyRatePercent = occupancyRate,
                    OccupancyStatus = h.OccupancyStatus,
                    RouteDistanceKm = routeKm,
                    StraightLineDistanceKm = straightKm,
                    IsReachableByOpenRoad = reachable,
                    RouteCoordinates = routeCoords
                });
            }

            return results;
        }
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6371.0;
        double dLat = (lat2 - lat1) * Math.PI / 180.0;
        double dLon = (lon2 - lon1) * Math.PI / 180.0;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                   Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return r * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    public Hospital? FindHospitalByIdBinary(int id)
    {
        lock (_lock) return BinarySearchService.SearchHospitalById(_hospitalAvl.InOrderValues(), id);
    }

    public bool SetRoadClosed(string roadId, bool isClosed)
    {
        lock (_lock)
        {
            if (!TryEdge(roadId, out int e)) return false;
            _undoStack.Push(new UndoRecord { ActionType = "ROAD_STATE", RoadId = roadId, PreviousRoadClosed = _city.EdgeClosed[e] });
            _city.SetEdgeClosed(e, isClosed);
            PersistRoads();
            return true;
        }
    }

    public object ToggleRoadAt(double lat, double lng)
    {
        lock (_lock)
        {
            int e = _city.NearestEdge(lat, lng);
            if (e < 0) return new { found = false, message = "Bu noktanın yakınında yol bulunamadı." };
            bool closed = !_city.EdgeClosed[e];
            SetRoadClosed(e.ToString(), closed);
            return new { found = true, edgeId = e.ToString(), name = _city.EdgeName[e], type = _city.EdgeType[e], closed, coordinates = _city.EdgePolyline(e) };
        }
    }

    public Hospital UpsertHospital(HospitalUpsertRequest dto)
    {
        lock (_lock)
        {
            Hospital h;
            if (dto.Id > 0 && _hospitalAvl.TrySearch(dto.Id, out var existing) && existing is not null)
            {
                _undoStack.Push(new UndoRecord { ActionType = "HOSPITAL_CAPACITY", HospitalId = existing.Id, PreviousHospitalOpen = existing.IsOpen, PreviousTotalCapacity = existing.TotalCapacity, PreviousOccupiedBeds = existing.OccupiedBeds });
                h = existing;
                h.Name = dto.Name; h.Lat = dto.Lat; h.Lng = dto.Lng; h.Address = dto.Address;
                h.NodeId = string.IsNullOrWhiteSpace(dto.NodeId) ? NearestNodeId(dto.Lat, dto.Lng) : dto.NodeId;
                h.IsOpen = dto.IsOpen; h.TotalCapacity = dto.TotalCapacity; h.OccupiedBeds = Math.Min(dto.OccupiedBeds, dto.TotalCapacity);
            }
            else
            {
                int newId = _hospitalAvl.InOrderValues().Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
                h = new Hospital { Id = newId, Name = dto.Name, Lat = dto.Lat, Lng = dto.Lng, Address = dto.Address, NodeId = string.IsNullOrWhiteSpace(dto.NodeId) ? NearestNodeId(dto.Lat, dto.Lng) : dto.NodeId, IsOpen = dto.IsOpen, TotalCapacity = dto.TotalCapacity, OccupiedBeds = Math.Min(dto.OccupiedBeds, dto.TotalCapacity) };
                _hospitalAvl.Insert(h.Id, h);
                _locationTrie.Insert(h.Name, $"{h.Name} [Hastane #{h.Id}]");
            }
            PersistHospitals();
            return h;
        }
    }

    public Ambulance AddAmbulance(AmbulanceCreateRequest dto)
    {
        lock (_lock)
        {
            int id = _ambulances.Select(a => a.Id).DefaultIfEmpty(0).Max() + 1;
            var amb = new Ambulance { Id = id, Code = dto.Code, HomeHospitalId = dto.HomeHospitalId, Lat = dto.Lat, Lng = dto.Lng, NodeId = string.IsNullOrWhiteSpace(dto.NodeId) ? NearestNodeId(dto.Lat, dto.Lng) : dto.NodeId, IsAvailable = true };
            _ambulances.Add(amb);
            PersistAmbulances();
            return amb;
        }
    }

    public bool DeleteAmbulance(int id)
    {
        lock (_lock)
        {
            var amb = _ambulances.FirstOrDefault(a => a.Id == id);
            if (amb is null) return false;
            _ambulances.Remove(amb);
            PersistAmbulances();
            return true;
        }
    }

    public Ambulance? UpdateAmbulance(int id, AmbulanceUpdateRequest dto)
    {
        lock (_lock)
        {
            var amb = _ambulances.FirstOrDefault(a => a.Id == id);
            if (amb is null) return null;
            amb.Lat = dto.Lat; amb.Lng = dto.Lng;
            amb.NodeId = string.IsNullOrWhiteSpace(dto.NodeId) ? NearestNodeId(dto.Lat, dto.Lng) : dto.NodeId;
            amb.IsAvailable = dto.IsAvailable;
            if (dto.IsAvailable) amb.AssignedRequestId = null;
            PersistAmbulances();
            return amb;
        }
    }

    public Ambulance? ReleaseAmbulance(int id)
    {
        lock (_lock)
        {
            var amb = _ambulances.FirstOrDefault(a => a.Id == id);
            if (amb is null) return null;

            int? linkedRequestId = amb.AssignedRequestId;
            amb.IsAvailable = true;
            amb.AssignedRequestId = null;

            if (linkedRequestId.HasValue)
            {
                var req = _requests.FirstOrDefault(r => r.Id == linkedRequestId.Value);
                if (req is not null && req.Status == RequestStatus.AmbulanceAssigned)
                {
                    req.Status = RequestStatus.Completed;
                    req.CompletedAtUtc ??= DateTime.UtcNow;
                    PersistRequests();
                }
            }

            PersistAmbulances();
            return amb;
        }
    }

    public HelpRequest CreateRequest(CreateHelpRequestDto dto)
    {
        lock (_lock)
        {
            int id = _requests.Select(r => r.Id).DefaultIfEmpty(100).Max() + 1;
            var req = new HelpRequest { Id = id, FirstName = dto.FirstName.Trim(), LastName = dto.LastName.Trim(), Description = dto.Description.Trim(), Lat = dto.Lat, Lng = dto.Lng, Address = dto.Address, NearestNodeId = NearestNodeId(dto.Lat, dto.Lng), Urgency = dto.Urgency, CreatedAtUtc = DateTime.UtcNow, Status = RequestStatus.Waiting };
            _requests.Add(req);
            _creationOrderQueue.Enqueue(req);
            _priorityQueue.Insert(req);
            PersistRequests();
            return req;
        }
    }

    public object ComputeHospitalRoutes(double lat, double lng)
    {
        lock (_lock)
        {
            int start = _city.NearestNode(lat, lng);
            if (start < 0) return new { found = false, recommended = (HospitalOption?)null, alternatives = new List<HospitalOption>(), reachableNodeCount = 0 };
            int[] hops = BfsAnalyzer.ComputeHops(_city, start);
            var eligible = _hospitalAvl.InOrderValues()
                .Where(h => h.IsOpen && h.FreeBeds > 0 && NodeIdx(h.NodeId) >= 0 && hops[NodeIdx(h.NodeId)] >= 0).ToList();
            _dij.Run(start, eligible.Select(h => NodeIdx(h.NodeId)).ToHashSet());
            var options = new List<HospitalOption>();
            foreach (var h in eligible)
            {
                var route = ToRouteResult(_dij.BuildRoute(NodeIdx(h.NodeId)));
                if (route.Found) options.Add(new HospitalOption { Hospital = h, DistanceKm = route.TotalDistanceKm, NodeIds = route.NodeIds, Coordinates = route.Coordinates });
            }
            var sorted = QuickSortService.SortByDistance(options);
            return new { found = sorted.Count > 0, recommended = sorted.FirstOrDefault(), alternatives = sorted.Skip(1).ToList(), reachableNodeCount = hops.Count(x => x >= 0) };
        }
    }

    /// Verilen düğümden: BFS ile erişilebilir, açık, boş yataklı hastaneler arasında en kısa yollu olanı (Dijkstra).
    private Hospital? RecommendHospital(int fromNode)
    {
        if (fromNode < 0) return null;
        int[] hops = BfsAnalyzer.ComputeHops(_city, fromNode);
        var eligible = _hospitalAvl.InOrderValues()
            .Where(h => h.IsOpen && h.FreeBeds > 0 && NodeIdx(h.NodeId) >= 0 && hops[NodeIdx(h.NodeId)] >= 0).ToList();
        if (eligible.Count == 0) return null;
        _dij.Run(fromNode, eligible.Select(h => NodeIdx(h.NodeId)).ToHashSet());
        var options = new List<HospitalOption>();
        foreach (var h in eligible)
        {
            double d = _dij.DistanceTo(NodeIdx(h.NodeId));
            if (!double.IsPositiveInfinity(d)) options.Add(new HospitalOption { Hospital = h, DistanceKm = Math.Round(d / 1000.0, 2) });
        }
        return QuickSortService.SortByDistance(options).FirstOrDefault()?.Hospital;
    }

    public object DispatchAmbulance(int requestId)
    {
        lock (_lock)
        {
            var req = _requests.FirstOrDefault(r => r.Id == requestId);
            if (req is null) return new { success = false, message = "Talep bulunamadı." };
            if (req.Status != RequestStatus.Waiting) return new { success = false, message = "Bu talebe zaten ambulans atanmış veya talep tamamlanmış." };
            var available = _ambulances.Where(a => a.IsAvailable && a.AssignedRequestId is null).ToList();
            if (available.Count == 0) return new { success = false, message = "Şu anda müsait ambulans bulunamadı." };
            int target = NodeIdx(req.NearestNodeId);
            if (target < 0) return new { success = false, message = "Talep konumu yol ağına bağlanamadı." };

            Ambulance? bestAmb = null; RouteResult? bestRoute = null;
            foreach (var amb in available)
            {
                int from = NodeIdx(amb.NodeId);
                if (from < 0) continue;
                _dij.Run(from, new HashSet<int> { target });
                var route = ToRouteResult(_dij.BuildRoute(target));
                if (route.Found && (bestRoute is null || route.TotalDistanceKm < bestRoute.TotalDistanceKm)) { bestRoute = route; bestAmb = amb; }
            }
            if (bestAmb is null || bestRoute is null) return new { success = false, message = "Kapalı yollar nedeniyle talebe ulaşabilen ambulans yok." };

            bestAmb.IsAvailable = false;
            bestAmb.AssignedRequestId = req.Id;
            req.Status = RequestStatus.AmbulanceAssigned;
            req.AssignedAmbulanceId = bestAmb.Id;
            _hospitalAvl.TrySearch(bestAmb.HomeHospitalId, out var homeHosp);
            var recommended = RecommendHospital(target);          // kapalı/dolu/erişilemeyen hastane önerilmez
            req.RecommendedHospitalId = recommended?.Id;
            PersistAmbulances();
            PersistRequests();
            return new { success = true, message = $"{bestAmb.Code} ambulansı #{req.Id} numaralı talebe atandı.", ambulance = bestAmb, homeHospital = homeHosp, recommendedHospital = recommended, request = req, route = bestRoute };
        }
    }

    public bool UpdateRequestStatus(int requestId, RequestStatus status)
    {
        lock (_lock)
        {
            var req = _requests.FirstOrDefault(r => r.Id == requestId);
            if (req is null) return false;
            req.Status = status;
            if (status == RequestStatus.Completed)
            {
                req.CompletedAtUtc ??= DateTime.UtcNow;
                var assigned = _ambulances.Where(a =>
                    (req.AssignedAmbulanceId.HasValue && a.Id == req.AssignedAmbulanceId.Value) ||
                    a.AssignedRequestId == req.Id).ToList();

                foreach (var amb in assigned)
                {
                    amb.IsAvailable = true;
                    amb.AssignedRequestId = null;
                }
            }
            PersistRequests();
            PersistAmbulances();
            return true;
        }
    }

    public bool UndoLastAdminAction()
    {
        lock (_lock)
        {
            if (!_undoStack.TryPop(out var rec) || rec is null) return false;

            if (rec.ActionType == "ZONE_CLOSE" && rec.ZoneId is not null)
            {
                _closedZones.RemoveAll(z => z.Id == rec.ZoneId);
                if (rec.PreviousEdgeStates is not null)
                {
                    foreach (var kv in rec.PreviousEdgeStates)
                        SetEdge(kv.Key, kv.Value);
                }
                PersistClosedZones();
                PersistRoads();
            }
            else if (rec.ActionType == "ZONE_OPEN" && rec.ZoneSnapshot is not null)
            {
                if (_closedZones.All(z => z.Id != rec.ZoneSnapshot.Id))
                    _closedZones.Add(rec.ZoneSnapshot);
                if (rec.PreviousEdgeStates is not null)
                {
                    foreach (var kv in rec.PreviousEdgeStates)
                        SetEdge(kv.Key, kv.Value);
                }
                PersistClosedZones();
                PersistRoads();
            }
            else if (rec.ActionType == "ROAD_STATE" && rec.PreviousRoadClosed.HasValue)
            {
                SetEdge(rec.RoadId, rec.PreviousRoadClosed.Value);
                PersistRoads();
            }
            else if (rec.ActionType == "HOSPITAL_CAPACITY" && rec.HospitalId.HasValue && _hospitalAvl.TrySearch(rec.HospitalId.Value, out var h) && h is not null)
            {
                h.IsOpen = rec.PreviousHospitalOpen ?? h.IsOpen;
                h.TotalCapacity = rec.PreviousTotalCapacity ?? h.TotalCapacity;
                h.OccupiedBeds = rec.PreviousOccupiedBeds ?? h.OccupiedBeds;
                PersistHospitals();
            }
            return true;
        }
    }

    public void ResetScenario()
    {
        lock (_lock)
        {
            var initial = LoadInitialScenario();
            _undoStack.Clear();
            _closedZones.Clear();
            for (int e = 0; e < _city.EdgeCount; e++) _city.SetEdgeClosed(e, false);
            RebuildStructures(initial.Hospitals, initial.Ambulances, initial.Requests);
            PersistAll();
        }
    }

    private void PersistAll() { PersistRoads(); PersistClosedZones(); PersistHospitals(); PersistAmbulances(); PersistRequests(); }
    private void PersistRoads()
    {
        var closed = new List<int>();
        for (int e = 0; e < _city.EdgeCount; e++) if (_city.EdgeClosed[e]) closed.Add(e);
        File.WriteAllText(Path.Combine(_dataDir, "closedRoads.json"), JsonSerializer.Serialize(closed, JsonOpts));
    }
    private void PersistClosedZones() => File.WriteAllText(Path.Combine(_dataDir, "closedZones.json"), JsonSerializer.Serialize(_closedZones, JsonOpts));
    private void PersistHospitals() => File.WriteAllText(Path.Combine(_dataDir, "hospitals.json"), JsonSerializer.Serialize(_hospitalAvl.InOrderValues(), JsonOpts));
    private void PersistAmbulances() => File.WriteAllText(Path.Combine(_dataDir, "ambulances.json"), JsonSerializer.Serialize(_ambulances, JsonOpts));
    private void PersistRequests() => File.WriteAllText(Path.Combine(_dataDir, "requests.json"), JsonSerializer.Serialize(_requests, JsonOpts));

    private static ScenarioSnapshot CreateFallbackScenario() => new()
    {
        Hospitals = new() { new() { Id = 1, Name = "Göztepe Prof. Dr. Süleyman Yalçın Şehir Hastanesi (örnek)", Lat = 40.9854, Lng = 29.0558, Address = "Kadıköy", IsOpen = true, TotalCapacity = 200, OccupiedBeds = 140 } },
        Ambulances = new() { new() { Id = 1, Code = "AMB-34-01", HomeHospitalId = 1, Lat = 40.9854, Lng = 29.0558, IsAvailable = true } }
    };
}
