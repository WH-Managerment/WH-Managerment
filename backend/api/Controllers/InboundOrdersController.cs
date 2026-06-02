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
public class InboundOrdersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly IWebHostEnvironment _env;

    public InboundOrdersController(AppDbContext db, AuditService audit, IWebHostEnvironment env)
    {
        _db = db;
        _audit = audit;
        _env = env;
    }

    // ==================== DTOs DÀNH RIÊNG CHO INBOUND ====================
    public record CreateInboundRequest(string AsnCode, string? SupplierName, string? VehiclePlate, List<CreateInboundItemRequest> Items);
    public record CreateInboundItemRequest(int ProductId, int ExpectedQty);
    public record GateCheckinRequest(string LicensePlate, string InputMethod); // InputMethod: AUTO | MANUAL
    public record PutawayRequest(List<PutawayItemRequest> Items);
    public record PutawayItemRequest(int ProductId, int ReceivedQty, int LocationId);

    // ==================== API ENDPOINTS ====================

    /// <summary>
    /// 1. Tạo ASN (Advance Shipping Notice) - Trạng thái: PENDING
    /// </summary>
    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> CreateASN([FromBody] CreateInboundRequest request)
    {
        if (await _db.InboundOrders.AnyAsync(i => i.AsnCode == request.AsnCode))
            return BadRequest(new ApiResponse<object>(false, "Mã ASN đã tồn tại.", null));

        if (request.Items == null || request.Items.Count == 0)
            return BadRequest(new ApiResponse<object>(false, "Danh sách sản phẩm không được trống.", null));

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var order = new InboundOrder
            {
                AsnCode = request.AsnCode,
                SupplierName = request.SupplierName,
                VehiclePlate = request.VehiclePlate?.ToUpper(),
                Status = InboundStatuses.Pending,
                CreatedAt = DateTime.UtcNow
            };

            _db.InboundOrders.Add(order);
            await _db.SaveChangesAsync();

            foreach (var item in request.Items)
            {
                var productExists = await _db.Products.AnyAsync(p => p.Id == item.ProductId && p.IsActive);
                if (!productExists)
                {
                    return BadRequest(new ApiResponse<object>(false, $"Sản phẩm ID {item.ProductId} không tồn tại hoặc đã ngừng hoạt động.", null));
                }

                var orderItem = new InboundOrderItem
                {
                    InboundOrderId = order.Id,
                    ProductId = item.ProductId,
                    ExpectedQty = item.ExpectedQty,
                    ReceivedQty = 0
                };
                _db.InboundOrderItems.Add(orderItem);
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await _audit.LogAsync("InboundOrder", order.Id, "CREATE_ASN", userId, "MANUAL", null, request);

            return Ok(new ApiResponse<object>(true, "Tạo đơn ASN thành công.", new { order.Id, order.AsnCode }));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi hệ thống: {ex.Message}", null));
        }
    }

    /// <summary>
    /// 2. Lấy danh sách Inbound Orders (có phân trang & lọc theo status)
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var query = _db.InboundOrders
            .Include(i => i.Items)
            .ThenInclude(item => item.Product)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(i => i.Status == status.ToUpper());

        var total = await query.CountAsync();
        var orders = await query
            .OrderByDescending(i => i.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        return Ok(new PagedResponse<List<InboundOrder>>(true, total, page, pageSize, orders));
    }

    /// <summary>
    /// 3. Lấy chi tiết Inbound Order
    /// </summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var order = await _db.InboundOrders
            .Include(i => i.Items)
            .ThenInclude(item => item.Product)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (order == null) return NotFound(new ApiResponse<object>(false, "Đơn nhập kho không tồn tại.", null));
        return Ok(new ApiResponse<InboundOrder>(true, null, order));
    }

    /// <summary>
    /// 4. Check-in Cổng (Gate LPR) - Nguyên tắc Hybrid Fallback (Auto điền / Cho phép sửa)
    /// Tìm đơn Pending gắn với biển số xe và chuyển trạng thái sang GATE_CHECKED.
    /// </summary>
    [HttpPost("gate-checkin")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> GateCheckin([FromBody] GateCheckinRequest request)
    {
        var plate = request.LicensePlate.ToUpper().Replace("-", "").Replace(".", "").Replace(" ", "");

        // Tìm đơn Pending có biển số xe khớp (chuẩn hóa biển số xe để tìm kiếm chính xác)
        var order = await _db.InboundOrders
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Status == InboundStatuses.Pending && 
                i.VehiclePlate != null && 
                i.VehiclePlate.Replace("-", "").Replace(".", "").Replace(" ", "") == plate);

        if (order == null)
        {
            return NotFound(new ApiResponse<object>(false, $"Không tìm thấy đơn hàng ASN ở trạng thái PENDING nào khớp với biển số xe '{request.LicensePlate}'.", null));
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var oldValues = new { order.Status, order.GateCheckedAt, order.LprDetectedPlate, order.PlateInputMethod };

        order.Status = InboundStatuses.GateChecked;
        order.GateCheckedAt = DateTime.UtcNow;
        order.LprDetectedPlate = request.LicensePlate.ToUpper();
        order.PlateInputMethod = request.InputMethod.ToUpper() == "AUTO" ? "AUTO" : "MANUAL";
        order.CheckedByUserId = userId;

        await _db.SaveChangesAsync();

        await _audit.LogAsync("InboundOrder", order.Id, "GATE_CHECKIN", userId, order.PlateInputMethod, oldValues, new { order.Status, order.LprDetectedPlate, order.PlateInputMethod });

        return Ok(new ApiResponse<object>(true, $"Xe '{request.LicensePlate}' check-in thành công. Đã gắn đơn ASN '{order.AsnCode}'.", order));
    }

    /// <summary>
    /// 5. Upload 2 Ảnh Bằng Chứng dỡ hàng (Ép buộc thủ kho chụp đủ 2 ảnh)
    /// Trạng thái chuyển từ GATE_CHECKED sang UNLOADING.
    /// </summary>
    [HttpPost("{id}/upload-evidence")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> UploadEvidence(int id, [FromForm] IFormFile photoPlate, [FromForm] IFormFile photoCargo)
    {
        var order = await _db.InboundOrders.FindAsync(id);
        if (order == null) return NotFound(new ApiResponse<object>(false, "Đơn nhập kho không tồn tại.", null));

        if (order.Status != InboundStatuses.GateChecked)
            return BadRequest(new ApiResponse<object>(false, $"Trạng thái đơn không hợp lệ. Đơn phải ở trạng thái GATE_CHECKED (Hiện tại: {order.Status}).", null));

        if (photoPlate == null || photoPlate.Length == 0 || photoCargo == null || photoCargo.Length == 0)
            return BadRequest(new ApiResponse<object>(false, "Yêu cầu chụp và tải lên đủ 2 ảnh: Ảnh biển số thực tế và Ảnh ngoại quan thùng hàng.", null));

        var uploadsFolder = Path.Combine(_env.ContentRootPath, "Uploads", "Inbound");
        if (!Directory.Exists(uploadsFolder)) Directory.CreateDirectory(uploadsFolder);

        // Lưu ảnh 1: Biển số
        var fileExtension1 = Path.GetExtension(photoPlate.FileName);
        var fileName1 = $"ASN_{order.AsnCode}_PLATE_{DateTime.UtcNow.Ticks}{fileExtension1}";
        var filePath1 = Path.Combine(uploadsFolder, fileName1);
        using (var stream = new FileStream(filePath1, FileMode.Create))
        {
            await photoPlate.CopyToAsync(stream);
        }

        // Lưu ảnh 2: Ngoại quan
        var fileExtension2 = Path.GetExtension(photoCargo.FileName);
        var fileName2 = $"ASN_{order.AsnCode}_CARGO_{DateTime.UtcNow.Ticks}{fileExtension2}";
        var filePath2 = Path.Combine(uploadsFolder, fileName2);
        using (var stream = new FileStream(filePath2, FileMode.Create))
        {
            await photoCargo.CopyToAsync(stream);
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        order.PhotoPlateUrl = $"/Uploads/Inbound/{fileName1}";
        order.PhotoCargoUrl = $"/Uploads/Inbound/{fileName2}";
        order.Status = InboundStatuses.Unloading;

        await _db.SaveChangesAsync();

        await _audit.LogAsync("InboundOrder", order.Id, "UPLOAD_EVIDENCE", userId, "MANUAL", null, new { order.PhotoPlateUrl, order.PhotoCargoUrl, order.Status });

        return Ok(new ApiResponse<object>(true, "Đã lưu 2 ảnh bằng chứng dỡ hàng thành công. Trạng thái chuyển sang dỡ hàng (UNLOADING).", new
        {
            order.Id,
            order.PhotoPlateUrl,
            order.PhotoCargoUrl,
            order.Status
        }));
    }

    /// <summary>
    /// 6. Kiểm đếm thực tế & cất trữ (Putaway)
    /// Trạng thái đơn chuyển sang COMPLETED, cộng dồn tồn kho Inventories (AVAILABLE).
    /// </summary>
    [HttpPost("{id}/putaway")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Putaway(int id, [FromBody] PutawayRequest request)
    {
        var order = await _db.InboundOrders
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (order == null) return NotFound(new ApiResponse<object>(false, "Đơn nhập kho không tồn tại.", null));

        if (order.Status != InboundStatuses.Unloading)
            return BadRequest(new ApiResponse<object>(false, $"Trạng thái đơn không hợp lệ. Đơn phải ở trạng thái UNLOADING để thực hiện kiểm đếm và cất trữ (Hiện tại: {order.Status}).", null));

        if (request.Items == null || request.Items.Count == 0)
            return BadRequest(new ApiResponse<object>(false, "Danh sách kiểm đếm putaway không được rỗng.", null));

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            foreach (var putawayItem in request.Items)
            {
                var orderItem = order.Items.FirstOrDefault(item => item.ProductId == putawayItem.ProductId);
                if (orderItem == null)
                {
                    return BadRequest(new ApiResponse<object>(false, $"Sản phẩm ID {putawayItem.ProductId} không nằm trong danh sách ASN này.", null));
                }

                var location = await _db.Locations.FindAsync(putawayItem.LocationId);
                if (location == null || !location.IsActive)
                {
                    return BadRequest(new ApiResponse<object>(false, $"Vị trí ID {putawayItem.LocationId} không tồn tại hoặc đã ngừng hoạt động.", null));
                }

                // Cập nhật số lượng kiểm đếm trong ASN Item
                orderItem.ReceivedQty = putawayItem.ReceivedQty;
                orderItem.LocationId = putawayItem.LocationId;

                // Cộng tồn kho (Inventory)
                var inventory = await _db.Inventories
                    .FirstOrDefaultAsync(inv => inv.ProductId == putawayItem.ProductId && 
                                                inv.LocationId == putawayItem.LocationId && 
                                                inv.Status == InventoryStatuses.Available);

                if (inventory == null)
                {
                    inventory = new Inventory
                    {
                        ProductId = putawayItem.ProductId,
                        LocationId = putawayItem.LocationId,
                        QtyOnHand = putawayItem.ReceivedQty,
                        QtyAllocated = 0,
                        Status = InventoryStatuses.Available,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _db.Inventories.Add(inventory);
                }
                else
                {
                    inventory.QtyOnHand += putawayItem.ReceivedQty;
                    inventory.UpdatedAt = DateTime.UtcNow;
                }

                // Ghi audit log biến động cho từng mặt hàng
                await _audit.LogAsync("Inventory", inventory.Id, "PUTAWAY_ADD", userId, "MANUAL", 
                    new { QtyBefore = inventory.QtyOnHand - putawayItem.ReceivedQty }, 
                    new { QtyAfter = inventory.QtyOnHand }, 
                    $"Cất hàng vào vị trí {location.Code} từ đơn ASN {order.AsnCode}");
            }

            // Chuyển trạng thái đơn nhập sang COMPLETED
            order.Status = InboundStatuses.Completed;
            order.CompletedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("InboundOrder", order.Id, "COMPLETED_INBOUND", userId, "MANUAL", null, new { order.Status, order.CompletedAt });

            return Ok(new ApiResponse<object>(true, "Đã hoàn tất kiểm đếm & cất kho thành công. Số lượng thực nhận đã được cộng vào tồn kho.", order));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi putaway: {ex.Message}", null));
        }
    }
}
