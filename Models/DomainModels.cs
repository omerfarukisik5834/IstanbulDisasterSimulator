namespace IstanbulDisasterSimulator.Models;

public enum UrgencyLevel
{
    Green = 1,
    Yellow = 2,
    Red = 3
}

public enum RequestStatus
{
    Waiting,
    AmbulanceAssigned,
    Completed
}

public sealed class ClosedZone
{
    public string Id { get; set; } = string.Empty;
    public double CenterLat { get; set; }
    public double CenterLng { get; set; }
    public double RadiusMeters { get; set; } = 200;
    public List<string> AffectedEdgeIds { get; set; } = new();
    public List<List<double[]>> RoadGeometries { get; set; } = new();
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Hospital
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
    public string Address { get; set; } = string.Empty;
    public string NodeId { get; set; } = string.Empty;
    public bool IsOpen { get; set; } = true;
    public int TotalCapacity { get; set; }
    public int OccupiedBeds { get; set; }

    public int FreeBeds => Math.Max(0, TotalCapacity - OccupiedBeds);
    public string OccupancyStatus =>
        !IsOpen ? "Kapalı" :
        FreeBeds == 0 ? "Dolu" :
        OccupiedBeds >= TotalCapacity * 0.8 ? "Yüksek" : "Uygun";
}

public sealed class Ambulance
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int HomeHospitalId { get; set; }
    public double Lat { get; set; }
    public double Lng { get; set; }
    public string NodeId { get; set; } = string.Empty;
    public bool IsAvailable { get; set; } = true;
    public int? AssignedRequestId { get; set; }
}

public sealed class HelpRequest
{
    public int Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
    public string Address { get; set; } = string.Empty;
    public string NearestNodeId { get; set; } = string.Empty;
    public UrgencyLevel Urgency { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Waiting;
    public int? AssignedAmbulanceId { get; set; }
    public int? RecommendedHospitalId { get; set; }
}

public sealed class ScenarioSnapshot
{
    public List<Hospital> Hospitals { get; set; } = new();
    public List<Ambulance> Ambulances { get; set; } = new();
    public List<HelpRequest> Requests { get; set; } = new();
}

public sealed class RouteResult
{
    public bool Found { get; set; }
    public string Message { get; set; } = string.Empty;
    public double TotalDistanceKm { get; set; }
    public List<string> NodeIds { get; set; } = new();
    public List<string> RoadIds { get; set; } = new();
    public List<double[]> Coordinates { get; set; } = new();
}

public sealed class HospitalOption
{
    public Hospital Hospital { get; set; } = null!;
    public double DistanceKm { get; set; }
    public List<string> NodeIds { get; set; } = new();
    public List<double[]> Coordinates { get; set; } = new();
}

public sealed class UndoRecord
{
    public string ActionType { get; set; } = string.Empty;
    public string RoadId { get; set; } = string.Empty;
    public bool? PreviousRoadClosed { get; set; }
    public string? ZoneId { get; set; }
    public ClosedZone? ZoneSnapshot { get; set; }
    public Dictionary<string, bool>? PreviousEdgeStates { get; set; }
    public int? HospitalId { get; set; }
    public bool? PreviousHospitalOpen { get; set; }
    public int? PreviousTotalCapacity { get; set; }
    public int? PreviousOccupiedBeds { get; set; }
}

public sealed record AdminLoginRequest(string Username, string Password);
public sealed record RoadStatusRequest(string RoadId, bool IsClosed);
public sealed record RoadToggleRequest(double Lat, double Lng);
public sealed record ClosedZoneCreateRequest(double CenterLat, double CenterLng, double RadiusMeters, List<List<double[]>>? RoadGeometries = null);
public sealed record HospitalUpsertRequest(int Id, string Name, double Lat, double Lng, string Address, string NodeId, bool IsOpen, int TotalCapacity, int OccupiedBeds);
public sealed record AmbulanceCreateRequest(string Code, int HomeHospitalId, double Lat, double Lng, string NodeId);
public sealed record AmbulanceUpdateRequest(double Lat, double Lng, string NodeId, bool IsAvailable);
public sealed record CreateHelpRequestDto(string FirstName, string LastName, string Description, double Lat, double Lng, string Address, UrgencyLevel Urgency);
public sealed record RequestStatusUpdateDto(RequestStatus Status);

public sealed class HospitalDetailDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string NodeId { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
    public bool IsOpen { get; set; }
    public int TotalCapacity { get; set; }
    public int OccupiedBeds { get; set; }
    public int FreeBeds { get; set; }
    public double OccupancyRatePercent { get; set; }
    public string OccupancyStatus { get; set; } = string.Empty;
    public double? RouteDistanceKm { get; set; }
    public double? StraightLineDistanceKm { get; set; }
    public bool IsReachableByOpenRoad { get; set; }
    public List<double[]>? RouteCoordinates { get; set; }
}