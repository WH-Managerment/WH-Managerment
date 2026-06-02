using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace api.Models;

/// <summary>
/// E-POD (Electronic Proof of Delivery) — Bằng chứng giao hàng.
/// Bao gồm: Ảnh bằng chứng, QR Token dùng 1 lần (TTL 15 phút), Geofencing GPS.
/// </summary>
public class DeliveryProof
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int OutboundOrderId { get; set; }

    [ForeignKey(nameof(OutboundOrderId))]
    public OutboundOrder OutboundOrder { get; set; } = null!;

    /// <summary>Ảnh bằng chứng giao (bảng hiệu / đại diện điểm nhận).</summary>
    [MaxLength(500)]
    public string? ProofPhotoUrl { get; set; }

    /// <summary>QR Token dùng 1 lần — Dynamic Token.</summary>
    [MaxLength(200)]
    public string? QrToken { get; set; }

    /// <summary>Thời gian hết hạn QR (TTL 15 phút).</summary>
    public DateTime? QrExpiresAt { get; set; }

    /// <summary>QR đã được quét chưa.</summary>
    public bool QrScanned { get; set; } = false;

    /// <summary>GPS Latitude tại thời điểm giao.</summary>
    [Column(TypeName = "decimal(10,7)")]
    public decimal? DeliveryLatitude { get; set; }

    /// <summary>GPS Longitude tại thời điểm giao.</summary>
    [Column(TypeName = "decimal(10,7)")]
    public decimal? DeliveryLongitude { get; set; }

    /// <summary>Khoảng cách GPS thực tế so với địa chỉ giao (m) — Haversine. Cần < 500m.</summary>
    [Column(TypeName = "decimal(10,2)")]
    public decimal? GeoDistanceMeters { get; set; }

    /// <summary>Geofencing hợp lệ: khoảng cách < 500m.</summary>
    public bool? IsWithinGeofence { get; set; }

    /// <summary>Trạng thái: PENDING, QR_GENERATED, VERIFIED, FAILED.</summary>
    [Required, MaxLength(20)]
    public string Status { get; set; } = "PENDING";

    public int? DriverUserId { get; set; }

    [ForeignKey(nameof(DriverUserId))]
    public User? DriverUser { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? VerifiedAt { get; set; }
}

/// <summary>
/// Custody Log — Log chuỗi trách nhiệm, ghi lại mọi trao nhận.
/// </summary>
public class CustodyLog
{
    [Key]
    public int Id { get; set; }

    [Required]
    public int OutboundOrderId { get; set; }

    [ForeignKey(nameof(OutboundOrderId))]
    public OutboundOrder OutboundOrder { get; set; } = null!;

    /// <summary>Hành động: PICKED_UP, IN_TRANSIT, DELIVERED, RETURNED.</summary>
    [Required, MaxLength(30)]
    public string Action { get; set; } = string.Empty;

    /// <summary>Người thực hiện (tài xế / thủ kho / khách).</summary>
    [MaxLength(200)]
    public string? ActorName { get; set; }

    public int? UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User? User { get; set; }

    [Column(TypeName = "decimal(10,7)")]
    public decimal? Latitude { get; set; }

    [Column(TypeName = "decimal(10,7)")]
    public decimal? Longitude { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
