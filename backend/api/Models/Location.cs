using System.ComponentModel.DataAnnotations;

namespace api.Models;

/// <summary>
/// Vị trí trong kho (Khu vực, Kệ, Ô). Dùng cho Putaway và Cycle Count.
/// </summary>
public class Location
{
    [Key]
    public int Id { get; set; }

    /// <summary>Mã vị trí duy nhất, ví dụ: A-01-03 (Khu A, Kệ 01, Ô 03).</summary>
    [Required, MaxLength(50)]
    public string Code { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? Zone { get; set; } // Khu vực: Receiving, Storage, Shipping, Quarantine

    [MaxLength(100)]
    public string? Aisle { get; set; } // Dãy kệ

    [MaxLength(50)]
    public string? Shelf { get; set; } // Kệ

    [MaxLength(50)]
    public string? Bin { get; set; } // Ô

    /// <summary>Loại vị trí: STORAGE, RECEIVING, SHIPPING, QUARANTINE (cho hàng hoàn/lỗi).</summary>
    [Required, MaxLength(20)]
    public string Type { get; set; } = LocationTypes.Storage;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Navigation
    public ICollection<Inventory> Inventories { get; set; } = new List<Inventory>();
}

public static class LocationTypes
{
    public const string Receiving = "RECEIVING";
    public const string Storage = "STORAGE";
    public const string Shipping = "SHIPPING";
    public const string Quarantine = "QUARANTINE"; // Khu cách ly cho hàng hoàn/lỗi
}
