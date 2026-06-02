using api.Data;
using api.DTOs;
using api.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace api.Services;

/// <summary>
/// Service ghi Audit Trail Log tự động — Nguyên tắc thiết kế cốt lõi 3.2.
/// </summary>
public class AuditService
{
    private readonly AppDbContext _db;

    public AuditService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Ghi 1 dòng audit log.
    /// </summary>
    public async Task LogAsync(string entityName, int entityId, string action, int? userId,
        string inputMethod = "MANUAL", object? oldValues = null, object? newValues = null, string? description = null, string? ipAddress = null)
    {
        var log = new AuditLog
        {
            EntityName = entityName,
            EntityId = entityId,
            Action = action,
            UserId = userId,
            InputMethod = inputMethod,
            OldValues = oldValues != null ? JsonSerializer.Serialize(oldValues) : null,
            NewValues = newValues != null ? JsonSerializer.Serialize(newValues) : null,
            Description = description,
            IpAddress = ipAddress,
            Timestamp = DateTime.UtcNow
        };

        _db.AuditLogs.Add(log);
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Lấy lịch sử audit cho 1 entity cụ thể.
    /// </summary>
    public async Task<List<AuditLog>> GetLogsForEntityAsync(string entityName, int entityId)
    {
        return await _db.AuditLogs
            .Where(a => a.EntityName == entityName && a.EntityId == entityId)
            .OrderByDescending(a => a.Timestamp)
            .ToListAsync();
    }
}
