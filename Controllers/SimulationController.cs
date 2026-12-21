using IstanbulDisasterSimulator.Models;
using IstanbulDisasterSimulator.Services;
using Microsoft.AspNetCore.Mvc;

namespace IstanbulDisasterSimulator.Controllers;

[ApiController]
[Route("api")]
public sealed class SimulationController : ControllerBase
{
    private const string DemoAdminToken = "demo-admin-session";
    private readonly DisasterSimulationService _service;

    public SimulationController(DisasterSimulationService service) => _service = service;

    private bool IsAdminAuthorized()
    {
        if (Request.Headers.TryGetValue("X-Admin-Token", out var headerToken) &&
            headerToken == DemoAdminToken)
        {
            return true;
        }

        if (Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            var value = authHeader.ToString();
            if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
                value["Bearer ".Length..].Trim() == DemoAdminToken)
            {
                return true;
            }
        }

        return false;
    }

    private IActionResult? RequireAdmin() =>
        IsAdminAuthorized()
            ? null
            : Unauthorized(new { message = "Bu işlem için admin modu gereklidir." });

    [HttpPost("auth/login")]
    public IActionResult Login([FromBody] AdminLoginRequest req) =>
        req.Username == "admin" && req.Password == "Admin123!"
            ? Ok(new { role = "Admin", token = DemoAdminToken })
            : Unauthorized(new { message = "Geçersiz kullanıcı adı veya şifre." });

    [HttpGet("overview")] public IActionResult Overview() => Ok(_service.GetOverview());
    [HttpGet("state")] public IActionResult State() => Ok(_service.GetMapState());
    [HttpGet("search")] public IActionResult Search([FromQuery] string prefix) => Ok(_service.SearchLocations(prefix));

    [HttpGet("hospitals/search")]
    public IActionResult SearchHospitals(
        [FromQuery] string q = "",
        [FromQuery] double? lat = null,
        [FromQuery] double? lng = null) =>
        Ok(_service.SearchHospitalDetails(q, lat, lng));

    [HttpGet("hospitals/{id:int}")]
    public IActionResult GetHospital(int id) =>
        _service.FindHospitalByIdBinary(id) is { } h ? Ok(h) : NotFound();

    [HttpPost("roads/status")]
    public IActionResult SetRoadStatus([FromBody] RoadStatusRequest req)
    {
        if (RequireAdmin() is { } denied) return denied;
        return _service.SetRoadClosed(req.RoadId, req.IsClosed) ? Ok() : NotFound();
    }

    [HttpPost("roads/toggle-at")]
    public IActionResult ToggleRoadAt([FromBody] RoadToggleRequest req)
    {
        if (RequireAdmin() is { } denied) return denied;
        return Ok(_service.ToggleRoadAt(req.Lat, req.Lng));
    }

    [HttpGet("roads/zones")] public IActionResult GetClosedZones() => Ok(_service.GetClosedZones());

    [HttpPost("roads/zones")]
    public IActionResult AddClosedZone([FromBody] ClosedZoneCreateRequest req)
    {
        if (RequireAdmin() is { } denied) return denied;
        return Ok(_service.AddClosedZone(req));
    }

    [HttpDelete("roads/zones/{zoneId}")]
    public IActionResult RemoveClosedZone(string zoneId)
    {
        if (RequireAdmin() is { } denied) return denied;

        var normalizedId = Uri.UnescapeDataString(zoneId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedId))
            return BadRequest(new { message = "Geçersiz bölge kimliği." });

        return _service.RemoveClosedZone(normalizedId)
            ? Ok(new { message = "Bölge açıldı.", zoneId = normalizedId })
            : NotFound(new { message = $"Kapalı bölge bulunamadı: {normalizedId}" });
    }

    [HttpPost("hospitals")]
    public IActionResult UpsertHospital([FromBody] HospitalUpsertRequest req)
    {
        if (RequireAdmin() is { } denied) return denied;
        return Ok(_service.UpsertHospital(req));
    }

    [HttpPost("ambulances")]
    public IActionResult AddAmbulance([FromBody] AmbulanceCreateRequest req)
    {
        if (RequireAdmin() is { } denied) return denied;

        if (req is null)
            return BadRequest(new { message = "Ambulans bilgisi zorunludur." });

        try
        {
            var created = _service.AddAmbulance(req);
            return Created($"/api/ambulances/{created}", created);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("ambulances/{id:int}")]
    public IActionResult DeleteAmbulance(int id)
    {
        if (RequireAdmin() is { } denied) return denied;
        return _service.DeleteAmbulance(id) ? NoContent() : NotFound(new { message = "Ambulans bulunamadı." });
    }

    [HttpPut("ambulances/{id:int}")]
    public IActionResult UpdateAmbulance(int id, [FromBody] AmbulanceUpdateRequest req)
    {
        if (RequireAdmin() is { } denied) return denied;
        return _service.UpdateAmbulance(id, req) is { } a ? Ok(a) : NotFound(new { message = "Ambulans bulunamadı." });
    }

    [HttpPost("ambulances/{id:int}/release")]
    public IActionResult ReleaseAmbulance(int id)
    {
        if (RequireAdmin() is { } denied) return denied;
        return _service.ReleaseAmbulance(id) is { } a ? Ok(a) : NotFound(new { message = "Ambulans bulunamadı." });
    }

    [HttpPost("requests")]
    public IActionResult CreateRequest([FromBody] CreateHelpRequestDto req) =>
        (string.IsNullOrWhiteSpace(req.FirstName) || string.IsNullOrWhiteSpace(req.LastName) || string.IsNullOrWhiteSpace(req.Description))
            ? BadRequest(new { message = "Ad, soyad ve açıklama zorunludur." })
            : Ok(_service.CreateRequest(req));

    [HttpGet("routes/hospitals")]
    public IActionResult Routes([FromQuery] double lat, [FromQuery] double lng) =>
        Ok(_service.ComputeHospitalRoutes(lat, lng));

    [HttpPost("requests/{id:int}/dispatch")]
    public IActionResult Dispatch(int id) => Ok(_service.DispatchAmbulance(id));

    [HttpPut("requests/{id:int}/status")]
    public IActionResult UpdateStatus(int id, [FromBody] RequestStatusUpdateDto req) =>
        _service.UpdateRequestStatus(id, req.Status) ? Ok() : NotFound();

    [HttpPost("admin/undo")]
    public IActionResult Undo()
    {
        if (RequireAdmin() is { } denied) return denied;
        return _service.UndoLastAdminAction() ? Ok() : BadRequest(new { message = "Geri alınacak işlem yok." });
    }

    [HttpPost("admin/reset")]
    public IActionResult Reset()
    {
        if (RequireAdmin() is { } denied) return denied;
        _service.ResetScenario();
        return Ok(new { message = "Senaryo sıfırlandı." });
    }
}