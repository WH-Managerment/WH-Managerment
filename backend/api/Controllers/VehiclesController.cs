using api.Data;
using api.DTOs;
using api.Models;
using api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class VehiclesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public VehiclesController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var query = _db.Vehicles.AsNoTracking().Where(v => v.IsActive);
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(v => v.Status == status.ToUpper());

        var total = await query.CountAsync();
        var vehicles = await query.OrderBy(v => v.LicensePlate)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(v => new VehicleDto(v.Id, v.LicensePlate, v.Model, v.Brand, v.MaxPayloadKg, v.MaxVolumeCbm, v.Status, v.IsActive, v.CreatedAt))
            .ToListAsync();

        return Ok(new PagedResponse<List<VehicleDto>>(true, total, page, pageSize, vehicles));
    }

    [HttpGet("available")]
    public async Task<IActionResult> GetAvailable()
    {
        var vehicles = await _db.Vehicles.AsNoTracking()
            .Where(v => v.IsActive && v.Status == VehicleStatuses.Available)
            .Select(v => new VehicleDto(v.Id, v.LicensePlate, v.Model, v.Brand, v.MaxPayloadKg, v.MaxVolumeCbm, v.Status, v.IsActive, v.CreatedAt))
            .ToListAsync();
        return Ok(new ApiResponse<List<VehicleDto>>(true, null, vehicles));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var v = await _db.Vehicles.FindAsync(id);
        if (v == null) return NotFound(new ApiResponse<object>(false, "Xe không tồn tại.", null));
        return Ok(new ApiResponse<VehicleDto>(true, null, new VehicleDto(v.Id, v.LicensePlate, v.Model, v.Brand, v.MaxPayloadKg, v.MaxVolumeCbm, v.Status, v.IsActive, v.CreatedAt)));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Create([FromBody] CreateVehicleRequest request)
    {
        if (await _db.Vehicles.AnyAsync(v => v.LicensePlate == request.LicensePlate))
            return BadRequest(new ApiResponse<object>(false, "Biển số xe đã tồn tại.", null));

        var vehicle = new Vehicle
        {
            LicensePlate = request.LicensePlate, Model = request.Model, Brand = request.Brand,
            MaxPayloadKg = request.MaxPayloadKg, MaxVolumeCbm = request.MaxVolumeCbm
        };
        _db.Vehicles.Add(vehicle);
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Vehicle", vehicle.Id, "CREATE", userId, "MANUAL", null, request);

        return CreatedAtAction(nameof(GetById), new { id = vehicle.Id },
            new ApiResponse<VehicleDto>(true, "Thêm xe thành công.",
                new VehicleDto(vehicle.Id, vehicle.LicensePlate, vehicle.Model, vehicle.Brand, vehicle.MaxPayloadKg, vehicle.MaxVolumeCbm, vehicle.Status, vehicle.IsActive, vehicle.CreatedAt)));
    }

    [HttpPut("{id}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateVehicleRequest request)
    {
        var vehicle = await _db.Vehicles.FindAsync(id);
        if (vehicle == null) return NotFound(new ApiResponse<object>(false, "Xe không tồn tại.", null));

        if (request.Model != null) vehicle.Model = request.Model;
        if (request.Brand != null) vehicle.Brand = request.Brand;
        if (request.MaxPayloadKg.HasValue) vehicle.MaxPayloadKg = request.MaxPayloadKg.Value;
        if (request.MaxVolumeCbm.HasValue) vehicle.MaxVolumeCbm = request.MaxVolumeCbm.Value;
        if (request.Status != null) vehicle.Status = request.Status.ToUpper();
        if (request.IsActive.HasValue) vehicle.IsActive = request.IsActive.Value;
        vehicle.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Vehicle", id, "UPDATE", userId, "MANUAL");

        return Ok(new ApiResponse<VehicleDto>(true, "Cập nhật thành công.",
            new VehicleDto(vehicle.Id, vehicle.LicensePlate, vehicle.Model, vehicle.Brand, vehicle.MaxPayloadKg, vehicle.MaxVolumeCbm, vehicle.Status, vehicle.IsActive, vehicle.CreatedAt)));
    }
}
