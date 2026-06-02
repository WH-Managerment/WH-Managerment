using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// ASN (Advance Shipping Notice) — Đơn hàng dự kiến nhập kho.
/// </summary>
public class InboundOrder
{
    [Key]
    public int Id { get; set; }

    /// <summary>Mã ASN duy nhất.</summary>
    [Required, MaxLength(50)]
    public string AsnCode { get; set; } = string.Empty;

    /// <summary>Nhà cung cấp / Nguồn hàng.</summary>
    [MaxLength(200)]
    public string? SupplierName { get; set; }

    /// <summary>Biển số xe vận chuyển — dùng cho LPR check-in cổng.</summary>
    [MaxLength(20)]
    public string? VehiclePlate { get; set; }

    /// <summary>Trạng thái: PENDING, GATE_CHECKED, UNLOADING, COMPLETED, CANCELLED.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = InboundStatuses.Pending;

    /// <summary>Ảnh 1: Biển số xe thực tế (bắt buộc).</summary>
    [MaxLength(500)]
    public string? PhotoPlateUrl { get; set; }

    /// <summary>Ảnh 2: Ngoại quan thùng hàng (bắt buộc).</summary>
    [MaxLength(500)]
    public string? PhotoCargoUrl { get; set; }

    /// <summary>Biển số do AI LPR nhận diện (auto-populate).</summary>
    [MaxLength(20)]
    public string? LprDetectedPlate { get; set; }

    /// <summary>Nguồn dữ liệu biển số: AUTO (AI) hoặc MANUAL.</summary>
    [MaxLength(10)]
    public string? PlateInputMethod { get; set; } // AUTO / MANUAL

    public DateTime? GateCheckedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public int? CheckedByUserId { get; set; }

    [ForeignKey(nameof(CheckedByUserId))]
    public User? CheckedByUser { get; set; }

    // Navigation
    public ICollection<InboundOrderItem> Items { get; set; } = new List<InboundOrderItem>();
}

public class InboundOrderItem
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int InboundOrderId { get; set; }

    [ForeignKey(nameof(InboundOrderId))]
    public InboundOrder InboundOrder { get; set; } = null!;

    [Required]
    public int ProductId { get; set; }

    [ForeignKey(nameof(ProductId))]
    public Product Product { get; set; } = null!;

    /// <summary>Số lượng dự kiến (theo ASN).</summary>
    public int ExpectedQty { get; set; }

    /// <summary>Số lượng thực nhận (sau kiểm đếm).</summary>
    public int ReceivedQty { get; set; }

    /// <summary>Vị trí cất trữ (Putaway).</summary>
    public int? LocationId { get; set; }

    [ForeignKey(nameof(LocationId))]
    public Location? Location { get; set; }
}

public static class InboundStatuses
{
    public const string Pending = "PENDING";
    public const string GateChecked = "GATE_CHECKED";
    public const string Unloading = "UNLOADING";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
}
