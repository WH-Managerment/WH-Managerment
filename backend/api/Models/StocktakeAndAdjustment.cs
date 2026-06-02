using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Phiếu kiểm kê (Cycle Count / Stocktake).
/// </summary>
public class StocktakeSession
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string SessionCode { get; set; } = string.Empty;

    /// <summary>Trạng thái: OPEN, IN_PROGRESS, COMPLETED.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = "OPEN";

    public int CreatedByUserId { get; set; }

    [ForeignKey(nameof(CreatedByUserId))]
    public User CreatedByUser { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public ICollection<StocktakeItem> Items { get; set; } = new List<StocktakeItem>();
}

public class StocktakeItem
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int SessionId { get; set; }

    [ForeignKey(nameof(SessionId))]
    public StocktakeSession Session { get; set; } = null!;

    [Required]
    public int ProductId { get; set; }

    [ForeignKey(nameof(ProductId))]
    public Product Product { get; set; } = null!;

    [Required]
    public int LocationId { get; set; }

    [ForeignKey(nameof(LocationId))]
    public Location Location { get; set; } = null!;

    /// <summary>Tồn kho theo hệ thống.</summary>
    public int SystemQty { get; set; }

    /// <summary>Tồn kho thực đếm.</summary>
    public int CountedQty { get; set; }

    /// <summary>Chênh lệch = CountedQty - SystemQty.</summary>
    [NotMapped]
    public int Variance => CountedQty - SystemQty;
}

/// <summary>
/// Điều chỉnh tồn kho (ADJUST_PLUS / ADJUST_MINUS). Cần Admin duyệt.
/// </summary>
public class StockAdjustment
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

    /// <summary>Loại: ADJUST_PLUS hoặc ADJUST_MINUS.</summary>
    [Required, MaxLength(20)]
    public string Type { get; set; } = string.Empty;

    public int Quantity { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }

    /// <summary>Trạng thái duyệt: PENDING, APPROVED, REJECTED.</summary>
    [Required, MaxLength(20)]
    public string ApprovalStatus { get; set; } = "PENDING";

    public int RequestedByUserId { get; set; }

    [ForeignKey(nameof(RequestedByUserId))]
    public User RequestedByUser { get; set; } = null!;

    public int? ApprovedByUserId { get; set; }

    [ForeignKey(nameof(ApprovedByUserId))]
    public User? ApprovedByUser { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ApprovedAt { get; set; }
}
