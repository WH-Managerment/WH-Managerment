using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Tồn kho: Qty_On_Hand (tồn thực), Qty_Allocated (đã giữ cho đơn xuất — chống double-selling).
/// Status: AVAILABLE, DAMAGED, RETURNED.
/// </summary>
public class Inventory
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int ProductId { get; set; }

    [ForeignKey(nameof(ProductId))]
    public Product Product { get; set; } = null!;

    [Required]
    public int LocationId { get; set; }

    [ForeignKey(nameof(LocationId))]
    public Location Location { get; set; } = null!;

    /// <summary>Tồn kho thực tế.</summary>
    public int QtyOnHand { get; set; }

    /// <summary>Số lượng đã giữ cho đơn xuất (Allocation) — chống double-selling.</summary>
    public int QtyAllocated { get; set; }

    /// <summary>Tồn khả dụng = OnHand - Allocated.</summary>
    [NotMapped]
    public int QtyAvailable => QtyOnHand - QtyAllocated;

    /// <summary>Trạng thái: AVAILABLE (cho xuất), DAMAGED (chặn xuất), RETURNED (chờ QC).</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = InventoryStatuses.Available;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public static class InventoryStatuses
{
    public const string Available = "AVAILABLE";
    public const string Damaged = "DAMAGED";
    public const string Returned = "RETURNED"; // Khu cách ly, chờ QC
}
