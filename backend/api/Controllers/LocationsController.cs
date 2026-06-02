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
public class LocationsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public LocationsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? type, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var query = _db.Locations.AsNoTracking().Where(l => l.IsActive);

        if (!string.IsNullOrWhiteSpace(type))
            query = query.Where(l => l.Type == type.ToUpper());

        var total = await query.CountAsync();
        var locations = await query
            .OrderBy(l => l.Code)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(l => new LocationDto(l.Id, l.Code, l.Zone, l.Aisle, l.Shelf, l.Bin, l.Type, l.IsActive, l.CreatedAt))
            .ToListAsync();

        return Ok(new PagedResponse<List<LocationDto>>(true, total, page, pageSize, locations));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var l = await _db.Locations.FindAsync(id);
        if (l == null) return NotFound(new ApiResponse<object>(false, "Vị trí không tồn tại.", null));

        return Ok(new ApiResponse<LocationDto>(true, null,
            new LocationDto(l.Id, l.Code, l.Zone, l.Aisle, l.Shelf, l.Bin, l.Type, l.IsActive, l.CreatedAt)));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Create([FromBody] CreateLocationRequest request)
    {
        if (await _db.Locations.AnyAsync(l => l.Code == request.Code))
            return BadRequest(new ApiResponse<object>(false, "Mã vị trí đã tồn tại.", null));

        var validTypes = new[] { LocationTypes.Receiving, LocationTypes.Storage, LocationTypes.Shipping, LocationTypes.Quarantine };
        if (!validTypes.Contains(request.Type.ToUpper()))
            return BadRequest(new ApiResponse<object>(false, $"Type không hợp lệ. Chỉ chấp nhận: {string.Join(", ", validTypes)}", null));

        var location = new Location
        {
            Code = request.Code,
            Zone = request.Zone,
            Aisle = request.Aisle,
            Shelf = request.Shelf,
            Bin = request.Bin,
            Type = request.Type.ToUpper()
        };

        _db.Locations.Add(location);
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Location", location.Id, "CREATE", userId, "MANUAL", null, request);

        return CreatedAtAction(nameof(GetById), new { id = location.Id },
            new ApiResponse<LocationDto>(true, "Tạo vị trí thành công.",
                new LocationDto(location.Id, location.Code, location.Zone, location.Aisle, location.Shelf, location.Bin, location.Type, location.IsActive, location.CreatedAt)));
    }

    [HttpPut("{id}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateLocationRequest request)
    {
        var location = await _db.Locations.FindAsync(id);
        if (location == null) return NotFound(new ApiResponse<object>(false, "Vị trí không tồn tại.", null));

        if (request.Zone != null) location.Zone = request.Zone;
        if (request.Aisle != null) location.Aisle = request.Aisle;
        if (request.Shelf != null) location.Shelf = request.Shelf;
        if (request.Bin != null) location.Bin = request.Bin;
        if (request.Type != null) location.Type = request.Type.ToUpper();
        if (request.IsActive.HasValue) location.IsActive = request.IsActive.Value;

        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Location", id, "UPDATE", userId, "MANUAL");

        return Ok(new ApiResponse<LocationDto>(true, "Cập nhật thành công.",
            new LocationDto(location.Id, location.Code, location.Zone, location.Aisle, location.Shelf, location.Bin, location.Type, location.IsActive, location.CreatedAt)));
    }
}
