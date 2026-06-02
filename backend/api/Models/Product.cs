using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// Hàng hóa trong kho. Chứa thông tin cần thiết cho AI ghép chuyến (trọng lượng, kích thước).
/// </summary>
public class Product
{
    [Key]
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string SKU { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    [MaxLength(100)]
    public string? Category { get; set; }

    /// <summary>Trọng lượng (kg) — dùng cho AI Bin Packing.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal WeightKg { get; set; }

    /// <summary>Chiều dài (cm).</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal LengthCm { get; set; }

    /// <summary>Chiều rộng (cm).</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal WidthCm { get; set; }

    /// <summary>Chiều cao (cm).</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal HeightCm { get; set; }

    /// <summary>Thể tích tính toán (cm³) — dùng cho AI Bin Packing.</summary>
    [NotMapped]
    public decimal VolumeCm3 => LengthCm * WidthCm * HeightCm;

    [MaxLength(100)]
    public string? Barcode { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation
    public ICollection<Inventory> Inventories { get; set; } = new List<Inventory>();
}
