using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Xe tải nội địa. Chứa thông số kỹ thuật (tải trọng, thể tích) cho AI ghép chuyến.
/// Trạng thái: Available (Sẵn sàng), InTransit (Đang chạy), Maintenance (Bảo dưỡng).
/// </summary>
public class Vehicle
{
    [Key]
    public int Id { get; set; }

    /// <summary>Biển số xe — cũng dùng cho LPR check-in cổng.</summary>
    [Required, MaxLength(20)]
    public string LicensePlate { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Model { get; set; }

    [MaxLength(100)]
    public string? Brand { get; set; }

    /// <summary>Tải trọng tối đa (kg) — AI dùng cho Bin Packing.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal MaxPayloadKg { get; set; }

    /// <summary>Thể tích tối đa (m³) — AI dùng cho Bin Packing.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal MaxVolumeCbm { get; set; }

    /// <summary>Trạng thái: AVAILABLE, IN_TRANSIT, MAINTENANCE.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = VehicleStatuses.Available;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation
    public ICollection<DriverAssignment> DriverAssignments { get; set; } = new List<DriverAssignment>();
    public ICollection<DispatchPlan> DispatchPlans { get; set; } = new List<DispatchPlan>();
}

public static class VehicleStatuses
{
    public const string Available = "AVAILABLE";
    public const string InTransit = "IN_TRANSIT";
    public const string Maintenance = "MAINTENANCE";
}
