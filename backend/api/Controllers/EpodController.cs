using api.Data;
using api.DTOs;
using api.Models;
using api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class EpodController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly IWebHostEnvironment _env;

    public EpodController(AppDbContext db, AuditService audit, IWebHostEnvironment env)
    {
        _db = db;
        _audit = audit;
        _env = env;
    }

    // ==================== DTOs NỘI BỘ ====================
    public record GenerateQrRequest(int OutboundOrderId);
    public record VerifyEpodRequest(int OutboundOrderId, string QrToken, decimal CustomerLatitude, decimal CustomerLongitude);

    // ==================== 1. TẠO DYNAMIC QR EPOD (TTL 15 PHÚT) ====================

    /// <summary>
    /// Tài xế sinh mã QR Token một lần cho Đơn xuất hàng (TTL 15 phút)
    /// </summary>
    [HttpPost("qr/generate")]
    [Authorize(Roles = UserRoles.Driver)]
    public async Task<IActionResult> GenerateQr([FromBody] GenerateQrRequest request)
    {
        var order = await _db.OutboundOrders
            .Include(o => o.DispatchPlan)
            .FirstOrDefaultAsync(o => o.Id == request.OutboundOrderId);

        if (order == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy đơn xuất hàng.", null));
        if (order.Status != OutboundStatuses.Dispatched)
            return BadRequest(new ApiResponse<object>(false, $"Đơn xuất phải ở trạng thái DISPATCHED (đang giao) để sinh mã QR E-POD (Hiện tại: {order.Status}).", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var token = Guid.NewGuid().ToString("N") + "-" + Convert.ToBase64String(BitConverter.GetBytes(DateTime.UtcNow.Ticks));

        var proof = await _db.DeliveryProofs
            .FirstOrDefaultAsync(dp => dp.OutboundOrderId == request.OutboundOrderId);

        if (proof == null)
        {
            proof = new DeliveryProof
            {
                OutboundOrderId = request.OutboundOrderId,
                QrToken = token,
                QrExpiresAt = DateTime.UtcNow.AddMinutes(15), // TTL 15 phút chuẩn đặc tả
                QrScanned = false,
                Status = "QR_GENERATED",
                DriverUserId = userId,
                CreatedAt = DateTime.UtcNow
            };
            _db.DeliveryProofs.Add(proof);
        }
        else
        {
            proof.QrToken = token;
            proof.QrExpiresAt = DateTime.UtcNow.AddMinutes(15);
            proof.QrScanned = false;
            proof.Status = "QR_GENERATED";
            proof.DriverUserId = userId;
            proof.CreatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();

        // Ghi nhận chuỗi trách nhiệm CustodyLog
        var custody = new CustodyLog
        {
            OutboundOrderId = request.OutboundOrderId,
            Action = "EPOD_QR_GENERATED",
            ActorName = User.FindFirstValue("FullName") ?? User.Identity?.Name,
            UserId = userId,
            Timestamp = DateTime.UtcNow,
            Notes = $"Tài xế sinh mã QR Token E-POD, hết hạn lúc {proof.QrExpiresAt:HH:mm:ss}"
        };
        _db.CustodyLogs.Add(custody);
        await _db.SaveChangesAsync();

        return Ok(new ApiResponse<object>(true, "Sinh mã Dynamic QR Token thành công, thời hạn sử dụng 15 phút.", new
        {
            proof.OutboundOrderId,
            proof.QrToken,
            proof.QrExpiresAt
        }));
    }

    // ==================== 2. TẢI ẢNH BẰNG CHỨNG GIAO HÀNG ====================

    /// <summary>
    /// Tài xế upload ảnh bằng chứng giao hàng (bảng hiệu / đại diện điểm nhận)
    /// </summary>
    [HttpPost("upload-proof/{orderId}")]
    [Authorize(Roles = UserRoles.Driver)]
    public async Task<IActionResult> UploadProofPhoto(int orderId, [FromForm] IFormFile photo)
    {
        var order = await _db.OutboundOrders.FindAsync(orderId);
        if (order == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy đơn xuất hàng.", null));

        if (photo == null || photo.Length == 0)
            return BadRequest(new ApiResponse<object>(false, "Ảnh bằng chứng không được để trống.", null));

        var proof = await _db.DeliveryProofs
            .FirstOrDefaultAsync(dp => dp.OutboundOrderId == orderId);

        if (proof == null)
            return BadRequest(new ApiResponse<object>(false, "Vui lòng sinh mã QR trước khi tải lên ảnh bằng chứng.", null));

        var uploadsFolder = Path.Combine(_env.ContentRootPath, "Uploads", "Epod");
        if (!Directory.Exists(uploadsFolder)) Directory.CreateDirectory(uploadsFolder);

        var fileExtension = Path.GetExtension(photo.FileName);
        var fileName = $"EPOD_{order.OrderCode}_{DateTime.UtcNow.Ticks}{fileExtension}";
        var filePath = Path.Combine(uploadsFolder, fileName);

        using (var stream = new FileStream(filePath, FileMode.Create))
        {
            await photo.CopyToAsync(stream);
        }

        proof.ProofPhotoUrl = $"/Uploads/Epod/{fileName}";
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var custody = new CustodyLog
        {
            OutboundOrderId = orderId,
            Action = "EPOD_PHOTO_UPLOADED",
            ActorName = User.FindFirstValue("FullName") ?? User.Identity?.Name,
            UserId = userId,
            Timestamp = DateTime.UtcNow,
            Notes = "Tài xế đã tải lên hình ảnh bằng chứng giao hàng thành công."
        };
        _db.CustodyLogs.Add(custody);
        await _db.SaveChangesAsync();

        return Ok(new ApiResponse<object>(true, "Tải lên ảnh bằng chứng giao hàng thành công.", new { proof.ProofPhotoUrl }));
    }

    // ==================== 3. XÁC THỰC E-POD & GEOFENCING GPS GIAO HÀNG ====================

    /// <summary>
    /// Khách hàng/NPP quét mã QR E-POD của tài xế. Backend xác thực GPS (Geofencing < 500m) bằng công thức Haversine.
    /// </summary>
    [HttpPost("verify")]
    [AllowAnonymous] // Cho phép Khách hàng không cần đăng nhập thực hiện quét verify
    public async Task<IActionResult> VerifyEpod([FromBody] VerifyEpodRequest request)
    {
        var order = await _db.OutboundOrders
            .Include(o => o.DispatchPlan)
            .ThenInclude(dp => dp!.Vehicle)
            .FirstOrDefaultAsync(o => o.Id == request.OutboundOrderId);

        if (order == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy đơn xuất hàng.", null));

        var proof = await _db.DeliveryProofs
            .FirstOrDefaultAsync(dp => dp.OutboundOrderId == request.OutboundOrderId);

        if (proof == null || proof.QrToken != request.QrToken)
            return BadRequest(new ApiResponse<object>(false, "Mã QR Token không trùng khớp hoặc không hợp lệ.", null));

        if (proof.QrExpiresAt < DateTime.UtcNow)
            return BadRequest(new ApiResponse<object>(false, "Mã QR Token đã hết hạn sử dụng (Thời hạn tối đa là 15 phút). Vui lòng yêu cầu tài xế sinh mã mới.", null));

        if (proof.QrScanned)
            return BadRequest(new ApiResponse<object>(false, "Mã QR Token đã được quét xác nhận trước đó.", null));

        if (string.IsNullOrWhiteSpace(proof.ProofPhotoUrl))
            return BadRequest(new ApiResponse<object>(false, "Xác nhận thất bại. Tài xế bắt buộc phải tải lên ảnh bằng chứng giao hàng (Ảnh bảng hiệu/Mặt khách) trước.", null));

        if (!order.Latitude.HasValue || !order.Longitude.HasValue)
            return BadRequest(new ApiResponse<object>(false, "Đơn xuất hàng không cấu hình GPS Latitude/Longitude để Geofencing.", null));

        // Tính khoảng cách bằng công thức toán học Haversine chuẩn đặc tả
        double distanceMeters = CalculateHaversineDistance(
            (double)order.Latitude.Value, (double)order.Longitude.Value,
            (double)request.CustomerLatitude, (double)request.CustomerLongitude);

        bool isWithinGeofence = distanceMeters <= 500.0; // Khoảng cách < 500m

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            proof.QrScanned = true;
            proof.DeliveryLatitude = request.CustomerLatitude;
            proof.DeliveryLongitude = request.CustomerLongitude;
            proof.GeoDistanceMeters = (decimal)distanceMeters;
            proof.IsWithinGeofence = isWithinGeofence;
            proof.VerifiedAt = DateTime.UtcNow;

            if (isWithinGeofence)
            {
                proof.Status = "VERIFIED";
                order.Status = OutboundStatuses.Delivered;

                // Cập nhật trạng thái xe tải nếu chuyến đi hoàn tất toàn bộ đơn
                if (order.DispatchPlanId.HasValue)
                {
                    var plan = await _db.DispatchPlans
                        .Include(p => p.OutboundOrders)
                        .Include(p => p.Vehicle)
                        .FirstOrDefaultAsync(p => p.Id == order.DispatchPlanId.Value);

                    if (plan != null)
                    {
                        // Kiểm tra xem tất cả các đơn trong chuyến này đã DELIVERED chưa
                        bool allDelivered = plan.OutboundOrders.All(o => o.Status == OutboundStatuses.Delivered || o.Id == order.Id);
                        if (allDelivered)
                        {
                            plan.Status = DispatchStatuses.Completed;
                            plan.CompletedAt = DateTime.UtcNow;
                            plan.Vehicle.Status = VehicleStatuses.Available; // Xe sẵn sàng trở lại
                        }
                    }
                }
            }
            else
            {
                proof.Status = "FAILED";
                return BadRequest(new ApiResponse<object>(false, $"Xác thực thất bại. Vị trí quét cách địa chỉ giao hàng thực tế {distanceMeters:F2} mét (Vượt quá giới hạn Geofencing 500m).", null));
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            // Ghi nhận chuỗi trách nhiệm CustodyLog
            var custody = new CustodyLog
            {
                OutboundOrderId = order.Id,
                Action = "EPOD_DELIVERED",
                ActorName = "Customer (NPP)",
                UserId = proof.DriverUserId,
                Latitude = request.CustomerLatitude,
                Longitude = request.CustomerLongitude,
                Timestamp = DateTime.UtcNow,
                Notes = $"Giao hàng thành công! Geofencing khoảng cách cách: {distanceMeters:F2}m (Hợp lệ <500m)."
            };
            _db.CustodyLogs.Add(custody);
            await _db.SaveChangesAsync();

            // Ghi audit log
            await _audit.LogAsync("OutboundOrder", order.Id, "DELIVER_COMPLETED", proof.DriverUserId, "AUTO", null, new { OrderStatus = order.Status, ProofStatus = proof.Status });

            return Ok(new ApiResponse<object>(true, $"Giao nhận thành công! Đã chốt Chuỗi Trách nhiệm (Chain of Custody). Khoảng cách địa lý: {distanceMeters:F2}m.", null));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi xác thực: {ex.Message}", null));
        }
    }

    /// <summary>
    /// Xem nhật ký Chuỗi trách nhiệm (Custody Logs) của đơn xuất hàng
    /// </summary>
    [HttpGet("custody-logs/{orderId}")]
    public async Task<IActionResult> GetCustodyLogs(int orderId)
    {
        var logs = await _db.CustodyLogs
            .Where(c => c.OutboundOrderId == orderId)
            .OrderBy(c => c.Timestamp)
            .ToListAsync();

        return Ok(new ApiResponse<List<CustodyLog>>(true, null, logs));
    }

    // ==================== CÔNG THỨC TOÁN HAVERSINE ====================
    private static double CalculateHaversineDistance(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371000; // Bán kính Trái Đất (mét)
        double dLat = ToRadians(lat2 - lat1);
        double dLon = ToRadians(lon2 - lon1);

        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                   Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private static double ToRadians(double val)
    {
        return (Math.PI / 180) * val;
    }
}
