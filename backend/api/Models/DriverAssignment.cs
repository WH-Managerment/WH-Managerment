using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Phân tài: Gắn tài xế vào xe cụ thể cho mỗi chuyến đi.
/// </summary>
public class DriverAssignment
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int DriverId { get; set; }

    [ForeignKey(nameof(DriverId))]
    public User Driver { get; set; } = null!;

    [Required]
    public int VehicleId { get; set; }

    [ForeignKey(nameof(VehicleId))]
    public Vehicle Vehicle { get; set; } = null!;

    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UnassignedAt { get; set; }

    /// <summary>Trạng thái: ACTIVE, COMPLETED, CANCELLED.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = "ACTIVE";
}
