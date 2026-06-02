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
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public UsersController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    /// <summary>Lấy danh sách users (Admin only).</summary>
    [HttpGet]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> GetAll([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var query = _db.Users.AsNoTracking().OrderByDescending(u => u.CreatedAt);
        var total = await query.CountAsync();
        var users = await query
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserDto(u.Id, u.FullName, u.Email, u.Username, u.Role, u.Phone, u.IsActive, u.CreatedAt))
            .ToListAsync();

        return Ok(new PagedResponse<List<UserDto>>(true, total, page, pageSize, users));
    }

    /// <summary>Lấy thông tin user theo ID.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound(new ApiResponse<object>(false, "User không tồn tại.", null));

        return Ok(new ApiResponse<UserDto>(true, null,
            new UserDto(user.Id, user.FullName, user.Email, user.Username, user.Role, user.Phone, user.IsActive, user.CreatedAt)));
    }

    /// <summary>Lấy thông tin user hiện tại (từ JWT token).</summary>
    [HttpGet("me")]
    public async Task<IActionResult> GetMe()
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return NotFound();

        return Ok(new ApiResponse<UserDto>(true, null,
            new UserDto(user.Id, user.FullName, user.Email, user.Username, user.Role, user.Phone, user.IsActive, user.CreatedAt)));
    }

    /// <summary>Cập nhật user (Admin only).</summary>
    [HttpPut("{id}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound(new ApiResponse<object>(false, "User không tồn tại.", null));

        var oldValues = new { user.FullName, user.Email, user.Phone, user.Role, user.IsActive };

        if (request.FullName != null) user.FullName = request.FullName;
        if (request.Email != null) user.Email = request.Email;
        if (request.Phone != null) user.Phone = request.Phone;
        if (request.Role != null) user.Role = request.Role;
        if (request.IsActive.HasValue) user.IsActive = request.IsActive.Value;
        user.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        var currentUserId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("User", id, "UPDATE", currentUserId, "MANUAL", oldValues, request);

        return Ok(new ApiResponse<UserDto>(true, "Cập nhật thành công.",
            new UserDto(user.Id, user.FullName, user.Email, user.Username, user.Role, user.Phone, user.IsActive, user.CreatedAt)));
    }

    /// <summary>Lấy danh sách tài xế (cho dropdown phân tài).</summary>
    [HttpGet("drivers")]
    public async Task<IActionResult> GetDrivers()
    {
        var drivers = await _db.Users.AsNoTracking()
            .Where(u => u.Role == UserRoles.Driver && u.IsActive)
            .Select(u => new UserDto(u.Id, u.FullName, u.Email, u.Username, u.Role, u.Phone, u.IsActive, u.CreatedAt))
            .ToListAsync();

        return Ok(new ApiResponse<List<UserDto>>(true, null, drivers));
    }
}
