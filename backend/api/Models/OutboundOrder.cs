using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Đơn xuất kho (Outbound Order).
/// </summary>
public class OutboundOrder
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string OrderCode { get; set; } = string.Empty;

    /// <summary>Tên khách hàng / NPP.</summary>
    [MaxLength(200)]
    public string? CustomerName { get; set; }

    [MaxLength(300)]
    public string? DeliveryAddress { get; set; }

    /// <summary>Tọa độ GPS để AI tính routing.</summary>
    [Column(TypeName = "decimal(10,7)")]
    public decimal? Latitude { get; set; }

    [Column(TypeName = "decimal(10,7)")]
    public decimal? Longitude { get; set; }

    /// <summary>Trạng thái: PENDING, ALLOCATED, DISPATCHED, DELIVERED, CANCELLED.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = OutboundStatuses.Pending;

    /// <summary>Tổng trọng lượng (kg) — tính từ items.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal TotalWeightKg { get; set; }

    /// <summary>Tổng thể tích (cm³) — tính từ items.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal TotalVolumeCm3 { get; set; }

    public int? DispatchPlanId { get; set; }

    [ForeignKey(nameof(DispatchPlanId))]
    public DispatchPlan? DispatchPlan { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation
    public ICollection<OutboundOrderItem> Items { get; set; } = new List<OutboundOrderItem>();
    public ICollection<DeliveryProof> DeliveryProofs { get; set; } = new List<DeliveryProof>();
}

public class OutboundOrderItem
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int OutboundOrderId { get; set; }

    [ForeignKey(nameof(OutboundOrderId))]
    public OutboundOrder OutboundOrder { get; set; } = null!;

    [Required]
    public int ProductId { get; set; }

    [ForeignKey(nameof(ProductId))]
    public Product Product { get; set; } = null!;

    public int Quantity { get; set; }

    public int? PickedFromLocationId { get; set; }

    [ForeignKey(nameof(PickedFromLocationId))]
    public Location? PickedFromLocation { get; set; }
}

public static class OutboundStatuses
{
    public const string Pending = "PENDING";
    public const string Allocated = "ALLOCATED"; // Qty_Allocated đã khóa
    public const string Dispatched = "DISPATCHED"; // Đã xuất bến
    public const string Delivered = "DELIVERED"; // E-POD xác nhận
    public const string Cancelled = "CANCELLED";
}
