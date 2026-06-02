using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Audit Trail Log — Dấu vết kiểm toán cho MỌI biến động dữ liệu.
/// Bắt buộc ghi: Action, User_ID, Timestamp, Input_Method (AUTO/MANUAL).
/// </summary>
public class AuditLog
{
    [Key]
    public int Id { get; set; }

    /// <summary>Bảng/Entity bị thay đổi.</summary>
    [Required, MaxLength(100)]
    public string EntityName { get; set; } = string.Empty;

    /// <summary>ID của record bị thay đổi.</summary>
    public int EntityId { get; set; }

    /// <summary>Hành động: CREATE, UPDATE, DELETE, ADJUST_PLUS, ADJUST_MINUS, GATE_CHECK, DELIVER, etc.</summary>
    [Required, MaxLength(50)]
    public string Action { get; set; } = string.Empty;

    /// <summary>Người thao tác.</summary>
    public int? UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User? User { get; set; }

    /// <summary>Nguồn dữ liệu: AUTO (AI tự điền) hoặc MANUAL (người nhập tay).</summary>
    [Required, MaxLength(10)]
    public string InputMethod { get; set; } = "MANUAL"; // AUTO / MANUAL

    /// <summary>Giá trị cũ (JSON snapshot).</summary>
    public string? OldValues { get; set; }

    /// <summary>Giá trị mới (JSON snapshot).</summary>
    public string? NewValues { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    /// <summary>Địa chỉ IP.</summary>
    [MaxLength(50)]
    public string? IpAddress { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
