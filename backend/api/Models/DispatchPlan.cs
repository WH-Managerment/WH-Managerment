using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Kế hoạch ghép chuyến (Dispatch Plan) — AI gom đơn vào xe.
/// Giao diện Kanban cho Manager kéo thả.
/// </summary>
public class DispatchPlan
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string PlanCode { get; set; } = string.Empty;

    [Required]
    public int VehicleId { get; set; }

    [ForeignKey(nameof(VehicleId))]
    public Vehicle Vehicle { get; set; } = null!;

    public int? DriverAssignmentId { get; set; }

    [ForeignKey(nameof(DriverAssignmentId))]
    public DriverAssignment? DriverAssignment { get; set; }

    /// <summary>Trạng thái: PLANNING, READY, DEPARTED, COMPLETED.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = DispatchStatuses.Planning;

    /// <summary>Khoảng cách ước tính (km) — từ Google Maps API. Dùng tính KPI xăng xe.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal? EstimatedDistanceKm { get; set; }

    /// <summary>ETA (thời gian dự kiến hoàn thành) — dùng tính KPI đúng giờ.</summary>
    public DateTime? EstimatedCompletionTime { get; set; }

    public DateTime? DepartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<DispatchPlanItem> Items { get; set; } = new List<DispatchPlanItem>();
    public ICollection<OutboundOrder> OutboundOrders { get; set; } = new List<OutboundOrder>();
}

/// <summary>
/// Chi tiết chuyến: thứ tự giao và thứ tự bốc LIFO.
/// </summary>
public class DispatchPlanItem
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int DispatchPlanId { get; set; }

    [ForeignKey(nameof(DispatchPlanId))]
    public DispatchPlan DispatchPlan { get; set; } = null!;

    [Required]
    public int OutboundOrderId { get; set; }

    [ForeignKey(nameof(OutboundOrderId))]
    public OutboundOrder OutboundOrder { get; set; } = null!;

    /// <summary>Thứ tự giao hàng (AI Routing): 1 = giao đầu tiên.</summary>
    public int DeliverySequence { get; set; }

    /// <summary>Thứ tự bốc LIFO: 1 = bốc lên xe đầu tiên (nằm trong cùng).</summary>
    public int LoadingSequence { get; set; }
}

public static class DispatchStatuses
{
    public const string Planning = "PLANNING";
    public const string Ready = "READY";
    public const string Departed = "DEPARTED";
    public const string Completed = "COMPLETED";
}
