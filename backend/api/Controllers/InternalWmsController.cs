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
public class InternalWmsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public InternalWmsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    // ==================== DTOs NỘI BỘ ====================
    public record CreateStocktakeRequest(string SessionCode, List<int> LocationIds);
    public record RecordCountRequest(List<StocktakeCountItem> Items);
    public record StocktakeCountItem(int ProductId, int LocationId, int CountedQty);
    public record RequestAdjustmentRequest(int ProductId, int LocationId, string Type, int Quantity, string? Reason);
    public record ReceiveReturnRequest(int ProductId, int LocationId, int Quantity, string? Reason);
    public record QcResolveRequest(int InventoryId, string Resolution); // Resolution: AVAILABLE | DAMAGED, TargetLocationId?

    // ==================== 1. TỒN KHO & TRẠNG THÁI ====================

    /// <summary>
    /// Xem danh sách tồn kho chi tiết (lọc theo Product, Location, Status)
    /// </summary>
    [HttpGet("inventory")]
    public async Task<IActionResult> GetInventory([FromQuery] int? productId, [FromQuery] int? locationId, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var query = _db.Inventories
            .Include(i => i.Product)
            .Include(i => i.Location)
            .AsNoTracking();

        if (productId.HasValue) query = query.Where(i => i.ProductId == productId.Value);
        if (locationId.HasValue) query = query.Where(i => i.LocationId == locationId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(i => i.Status == status.ToUpper());

        var total = await query.CountAsync();
        var data = await query
            .OrderBy(i => i.Location.Code)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(i => new InventoryDto(i.Id, i.ProductId, i.Product.Name, i.Product.SKU, i.LocationId, i.Location.Code, i.QtyOnHand, i.QtyAllocated, i.QtyAvailable, i.Status))
            .ToListAsync();

        return Ok(new PagedResponse<List<InventoryDto>>(true, total, page, pageSize, data));
    }

    // ==================== 2. KIỂM KÊ (CYCLE COUNT / STOCKTAKE) ====================

    /// <summary>
    /// Tạo phiên kiểm kê cho danh sách các vị trí
    /// </summary>
    [HttpPost("stocktake")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> CreateStocktake([FromBody] CreateStocktakeRequest request)
    {
        if (await _db.StocktakeSessions.AnyAsync(s => s.SessionCode == request.SessionCode))
            return BadRequest(new ApiResponse<object>(false, "Mã phiên kiểm kê đã tồn tại.", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var session = new StocktakeSession
            {
                SessionCode = request.SessionCode,
                Status = "OPEN",
                CreatedByUserId = userId,
                CreatedAt = DateTime.UtcNow
            };
            _db.StocktakeSessions.Add(session);
            await _db.SaveChangesAsync();

            // Tự động lấy toàn bộ sản phẩm đang có tồn kho tại các vị trí kiểm kê
            var inventories = await _db.Inventories
                .Where(i => request.LocationIds.Contains(i.LocationId))
                .ToListAsync();

            foreach (var inv in inventories)
            {
                var item = new StocktakeItem
                {
                    SessionId = session.Id,
                    ProductId = inv.ProductId,
                    LocationId = inv.LocationId,
                    SystemQty = inv.QtyOnHand,
                    CountedQty = 0
                };
                _db.StocktakeItems.Add(item);
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("StocktakeSession", session.Id, "CREATE_STOCKTAKE", userId);

            return Ok(new ApiResponse<object>(true, "Tạo phiên kiểm kê thành công.", session));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi tạo kiểm kê: {ex.Message}", null));
        }
    }

    /// <summary>
    /// Ghi nhận số lượng thực đếm (Counted Qty)
    /// </summary>
    [HttpPost("stocktake/{sessionId}/count")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> RecordCount(int sessionId, [FromBody] RecordCountRequest request)
    {
        var session = await _db.StocktakeSessions
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == sessionId);

        if (session == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy phiên kiểm kê.", null));
        if (session.Status == "COMPLETED")
            return BadRequest(new ApiResponse<object>(false, "Phiên kiểm kê đã hoàn tất, không thể ghi thêm.", null));

        session.Status = "IN_PROGRESS";

        foreach (var countItem in request.Items)
        {
            var item = session.Items.FirstOrDefault(i => i.ProductId == countItem.ProductId && i.LocationId == countItem.LocationId);
            if (item != null)
            {
                item.CountedQty = countItem.CountedQty;
            }
            else
            {
                // Trường hợp kiểm kê phát hiện hàng mới tại vị trí chưa có tồn kho trong hệ thống
                var newItem = new StocktakeItem
                {
                    SessionId = sessionId,
                    ProductId = countItem.ProductId,
                    LocationId = countItem.LocationId,
                    SystemQty = 0,
                    CountedQty = countItem.CountedQty
                };
                _db.StocktakeItems.Add(newItem);
            }
        }

        await _db.SaveChangesAsync();
        return Ok(new ApiResponse<object>(true, "Ghi nhận số liệu kiểm đếm thành công.", null));
    }

    /// <summary>
    /// Hoàn tất phiên kiểm kê và tự động sinh phiếu điều chỉnh (Adjustment) cho các dòng chênh lệch
    /// </summary>
    [HttpPost("stocktake/{sessionId}/complete")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> CompleteStocktake(int sessionId)
    {
        var session = await _db.StocktakeSessions
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == sessionId);

        if (session == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy phiên kiểm kê.", null));
        if (session.Status == "COMPLETED")
            return BadRequest(new ApiResponse<object>(false, "Phiên kiểm kê này đã được hoàn tất trước đó.", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            session.Status = "COMPLETED";
            session.CompletedAt = DateTime.UtcNow;

            // Kiểm tra sai lệch để sinh phiếu StockAdjustment tự động
            foreach (var item in session.Items)
            {
                if (item.Variance != 0)
                {
                    var adjustment = new StockAdjustment
                    {
                        ProductId = item.ProductId,
                        LocationId = item.LocationId,
                        Type = item.Variance > 0 ? "ADJUST_PLUS" : "ADJUST_MINUS",
                        Quantity = Math.Abs(item.Variance),
                        Reason = $"Tự động sinh từ phiên kiểm kê {session.SessionCode}",
                        ApprovalStatus = "PENDING",
                        RequestedByUserId = userId,
                        CreatedAt = DateTime.UtcNow
                    };
                    _db.StockAdjustments.Add(adjustment);
                }
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("StocktakeSession", session.Id, "COMPLETE_STOCKTAKE", userId);

            return Ok(new ApiResponse<object>(true, "Hoàn tất kiểm kê. Các dòng lệch đã được tự động tạo phiếu yêu cầu điều chỉnh gửi Admin phê duyệt.", session));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi hoàn tất kiểm kê: {ex.Message}", null));
        }
    }

    // ==================== 3. ĐIỀU CHỈNH TỒN KHO (STOCK ADJUSTMENTS) ====================

    /// <summary>
    /// Đề xuất điều chỉnh tồn kho thủ công (Trạng thái: PENDING)
    /// </summary>
    [HttpPost("adjustment/request")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> RequestAdjustment([FromBody] RequestAdjustmentRequest request)
    {
        var validTypes = new[] { "ADJUST_PLUS", "ADJUST_MINUS" };
        if (!validTypes.Contains(request.Type.ToUpper()))
            return BadRequest(new ApiResponse<object>(false, "Loại điều chỉnh không hợp lệ (Chỉ nhận ADJUST_PLUS hoặc ADJUST_MINUS).", null));

        var product = await _db.Products.FindAsync(request.ProductId);
        if (product == null || !product.IsActive) return BadRequest(new ApiResponse<object>(false, "Sản phẩm không hợp lệ.", null));

        var location = await _db.Locations.FindAsync(request.LocationId);
        if (location == null || !location.IsActive) return BadRequest(new ApiResponse<object>(false, "Vị trí không hợp lệ.", null));

        // Kiểm tra xem ADJUST_MINUS có đủ tồn kho không
        if (request.Type.ToUpper() == "ADJUST_MINUS")
        {
            var inventory = await _db.Inventories.FirstOrDefaultAsync(i => i.ProductId == request.ProductId && i.LocationId == request.LocationId && i.Status == InventoryStatuses.Available);
            if (inventory == null || inventory.QtyAvailable < request.Quantity)
                return BadRequest(new ApiResponse<object>(false, $"Tồn kho khả dụng hiện tại không đủ để giảm {request.Quantity}.", null));
        }

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var adj = new StockAdjustment
        {
            ProductId = request.ProductId,
            LocationId = request.LocationId,
            Type = request.Type.ToUpper(),
            Quantity = request.Quantity,
            Reason = request.Reason,
            ApprovalStatus = "PENDING",
            RequestedByUserId = userId,
            CreatedAt = DateTime.UtcNow
        };

        _db.StockAdjustments.Add(adj);
        await _db.SaveChangesAsync();

        await _audit.LogAsync("StockAdjustment", adj.Id, "REQUEST_ADJUSTMENT", userId);

        return Ok(new ApiResponse<object>(true, "Đã gửi yêu cầu điều chỉnh tồn kho. Đang chờ Admin duyệt.", adj));
    }

    /// <summary>
    /// Phê duyệt phiếu điều chỉnh tồn kho (Admin only) - Cập nhật tồn kho cứng
    /// </summary>
    [HttpPost("adjustment/{id}/approve")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> ApproveAdjustment(int id)
    {
        var adj = await _db.StockAdjustments
            .Include(a => a.Location)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (adj == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy phiếu điều chỉnh.", null));
        if (adj.ApprovalStatus != "PENDING")
            return BadRequest(new ApiResponse<object>(false, "Phiên điều chỉnh này đã được xử lý trước đó.", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var inventory = await _db.Inventories
                .FirstOrDefaultAsync(i => i.ProductId == adj.ProductId && i.LocationId == adj.LocationId && i.Status == InventoryStatuses.Available);

            int oldQty = inventory?.QtyOnHand ?? 0;

            if (adj.Type == "ADJUST_PLUS")
            {
                if (inventory == null)
                {
                    inventory = new Inventory
                    {
                        ProductId = adj.ProductId,
                        LocationId = adj.LocationId,
                        QtyOnHand = adj.Quantity,
                        QtyAllocated = 0,
                        Status = InventoryStatuses.Available,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _db.Inventories.Add(inventory);
                }
                else
                {
                    inventory.QtyOnHand += adj.Quantity;
                    inventory.UpdatedAt = DateTime.UtcNow;
                }
            }
            else // ADJUST_MINUS
            {
                if (inventory == null || inventory.QtyAvailable < adj.Quantity)
                {
                    return BadRequest(new ApiResponse<object>(false, "Không thể duyệt. Tồn khả dụng hiện tại không đủ.", null));
                }
                inventory.QtyOnHand -= adj.Quantity;
                inventory.UpdatedAt = DateTime.UtcNow;
            }

            adj.ApprovalStatus = "APPROVED";
            adj.ApprovedByUserId = userId;
            adj.ApprovedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            // Lưu log biến động tồn kho kiểm toán
            await _audit.LogAsync("Inventory", inventory!.Id, adj.Type, userId, "MANUAL", 
                new { QtyBefore = oldQty }, new { QtyAfter = inventory.QtyOnHand }, 
                $"Duyệt phiếu điều chỉnh bởi Admin. Lý do: {adj.Reason}");

            return Ok(new ApiResponse<object>(true, "Đã phê duyệt và cập nhật số liệu tồn kho thành công.", adj));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi duyệt: {ex.Message}", null));
        }
    }

    /// <summary>
    /// Từ chối phiếu điều chỉnh tồn kho (Admin only)
    /// </summary>
    [HttpPost("adjustment/{id}/reject")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> RejectAdjustment(int id)
    {
        var adj = await _db.StockAdjustments.FindAsync(id);
        if (adj == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy phiếu điều chỉnh.", null));
        if (adj.ApprovalStatus != "PENDING")
            return BadRequest(new ApiResponse<object>(false, "Phiên điều chỉnh này đã được xử lý trước đó.", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        adj.ApprovalStatus = "REJECTED";
        adj.ApprovedByUserId = userId;
        adj.ApprovedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        await _audit.LogAsync("StockAdjustment", adj.Id, "REJECT_ADJUSTMENT", userId);

        return Ok(new ApiResponse<object>(true, "Đã từ chối phiếu điều chỉnh.", adj));
    }

    // ==================== 4. LOGISTICS NGƯỢC (REVERSE LOGISTICS) ====================

    /// <summary>
    /// Tiếp nhận hàng hoàn từ khách - Nhập vào vị trí cách ly (QUARANTINE) với trạng thái RETURNED
    /// </summary>
    [HttpPost("reverse-logistics/receive")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> ReceiveReturn([FromBody] ReceiveReturnRequest request)
    {
        var location = await _db.Locations.FindAsync(request.LocationId);
        if (location == null || location.Type != LocationTypes.Quarantine)
            return BadRequest(new ApiResponse<object>(false, "Vị trí tiếp nhận hàng hoàn bắt buộc phải thuộc Khu cách ly (QUARANTINE).", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var inventory = await _db.Inventories
                .FirstOrDefaultAsync(i => i.ProductId == request.ProductId && i.LocationId == request.LocationId && i.Status == InventoryStatuses.Returned);

            int oldQty = inventory?.QtyOnHand ?? 0;

            if (inventory == null)
            {
                inventory = new Inventory
                {
                    ProductId = request.ProductId,
                    LocationId = request.LocationId,
                    QtyOnHand = request.Quantity,
                    QtyAllocated = 0,
                    Status = InventoryStatuses.Returned,
                    UpdatedAt = DateTime.UtcNow
                };
                _db.Inventories.Add(inventory);
            }
            else
            {
                inventory.QtyOnHand += request.Quantity;
                inventory.UpdatedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("Inventory", inventory.Id, "RECEIVE_RETURN", userId, "MANUAL", 
                new { QtyBefore = oldQty }, new { QtyAfter = inventory.QtyOnHand }, 
                $"Tiếp nhận hàng hoàn. Lý do: {request.Reason}");

            return Ok(new ApiResponse<object>(true, "Đã tiếp nhận hàng hoàn vào khu cách ly.", inventory));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi tiếp nhận hàng hoàn: {ex.Message}", null));
        }
    }

    /// <summary>
    /// QC Phân loại hàng hoàn (QC Resolution)
    /// Đổi trạng thái từ RETURNED sang AVAILABLE (và chuyển kệ STORAGE) hoặc DAMAGED (chặn xuất)
    /// </summary>
    [HttpPost("reverse-logistics/qc-resolve")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> QcResolve([FromBody] QcResolveRequest request)
    {
        var validResolutions = new[] { InventoryStatuses.Available, InventoryStatuses.Damaged };
        if (!validResolutions.Contains(request.Resolution.ToUpper()))
            return BadRequest(new ApiResponse<object>(false, "Kết quả QC không hợp lệ. Chỉ chấp nhận AVAILABLE (Tái sử dụng) hoặc DAMAGED (Hỏng/Hủy).", null));

        var inv = await _db.Inventories
            .Include(i => i.Location)
            .FirstOrDefaultAsync(i => i.Id == request.InventoryId);

        if (inv == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy bản ghi tồn kho cách ly.", null));
        if (inv.Status != InventoryStatuses.Returned)
            return BadRequest(new ApiResponse<object>(false, "Chỉ hàng hoàn cách ly (trạng thái RETURNED) mới cần QC phân loại.", null));

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var oldValues = new { inv.Status, inv.LocationId, inv.QtyOnHand };

            if (request.Resolution.ToUpper() == InventoryStatuses.Available)
            {
                // Khi tái sử dụng, tìm vị trí lưu trữ STORAGE ngẫu nhiên hoặc tạo mới tại vị trí cũ nhưng đổi trạng thái
                var storageLocation = await _db.Locations.FirstOrDefaultAsync(l => l.Type == LocationTypes.Storage && l.IsActive);
                if (storageLocation == null)
                    return BadRequest(new ApiResponse<object>(false, "Không tìm thấy vị trí kho thường (STORAGE) nào khả dụng để tái nhập hàng.", null));

                // Giảm tồn kho ở Quarantine
                inv.QtyOnHand = 0; // Giải phóng Quarantine record

                // Tăng tồn kho ở kệ STORAGE thường
                var targetInv = await _db.Inventories
                    .FirstOrDefaultAsync(i => i.ProductId == inv.ProductId && i.LocationId == storageLocation.Id && i.Status == InventoryStatuses.Available);

                if (targetInv == null)
                {
                    targetInv = new Inventory
                    {
                        ProductId = inv.ProductId,
                        LocationId = storageLocation.Id,
                        QtyOnHand = oldValues.QtyOnHand,
                        QtyAllocated = 0,
                        Status = InventoryStatuses.Available,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _db.Inventories.Add(targetInv);
                }
                else
                {
                    targetInv.QtyOnHand += oldValues.QtyOnHand;
                    targetInv.UpdatedAt = DateTime.UtcNow;
                }
            }
            else // DAMAGED (Chuyển sang hỏng, giữ nguyên vị trí cách ly hoặc kệ lỗi)
            {
                inv.Status = InventoryStatuses.Damaged;
                inv.UpdatedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("Inventory", inv.Id, "QC_RESOLVE", userId, "MANUAL", oldValues, new { Resolution = request.Resolution });

            return Ok(new ApiResponse<object>(true, $"QC đánh giá hoàn tất. Kết quả phân loại: {request.Resolution.ToUpper()}.", null));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi QC phân loại: {ex.Message}", null));
        }
    }
}
