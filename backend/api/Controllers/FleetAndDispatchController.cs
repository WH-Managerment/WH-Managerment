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
public class FleetAndDispatchController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public FleetAndDispatchController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    // ==================== DTOs NỘI BỘ ====================
    public record CreateDispatchPlanRequest(string PlanCode, int VehicleId, int? DriverAssignmentId, decimal? EstimatedDistanceKm, DateTime? EstimatedCompletionTime, List<DispatchPlanItemInput> Orders);
    public record DispatchPlanItemInput(int OutboundOrderId, int DeliverySequence, int LoadingSequence);
    public record KanbanMoveRequest(int CurrentPlanId, int TargetPlanId, int OutboundOrderId);
    public record OutboundOrderInput(string OrderCode, string? CustomerName, string? DeliveryAddress, decimal Latitude, decimal Longitude, List<OutboundOrderItemInput> Items);
    public record OutboundOrderItemInput(int ProductId, int Quantity);

    // ==================== 1. ĐƠN XUẤT KHO (OUTBOUND ORDERS) & ALLOCATION ====================

    /// <summary>
    /// Tạo Đơn Xuất Kho (Outbound Order) - Trạng thái: PENDING
    /// </summary>
    [HttpPost("orders")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> CreateOrder([FromBody] OutboundOrderInput request)
    {
        if (await _db.OutboundOrders.AnyAsync(o => o.OrderCode == request.OrderCode))
            return BadRequest(new ApiResponse<object>(false, "Mã đơn hàng đã tồn tại.", null));

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            decimal totalWeight = 0;
            decimal totalVolume = 0;
            var items = new List<OutboundOrderItem>();

            foreach (var item in request.Items)
            {
                var product = await _db.Products.FindAsync(item.ProductId);
                if (product == null || !product.IsActive)
                    return BadRequest(new ApiResponse<object>(false, $"Sản phẩm ID {item.ProductId} không tồn tại hoặc đã ngừng hoạt động.", null));

                totalWeight += product.WeightKg * item.Quantity;
                totalVolume += product.VolumeCm3 * item.Quantity;

                items.Add(new OutboundOrderItem
                {
                    ProductId = item.ProductId,
                    Quantity = item.Quantity
                });
            }

            var order = new OutboundOrder
            {
                OrderCode = request.OrderCode,
                CustomerName = request.CustomerName,
                DeliveryAddress = request.DeliveryAddress,
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                TotalWeightKg = totalWeight,
                TotalVolumeCm3 = totalVolume,
                Status = OutboundStatuses.Pending,
                CreatedAt = DateTime.UtcNow
            };

            _db.OutboundOrders.Add(order);
            await _db.SaveChangesAsync();

            foreach (var item in items)
            {
                item.OutboundOrderId = order.Id;
                _db.OutboundOrderItems.Add(item);
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await _audit.LogAsync("OutboundOrder", order.Id, "CREATE_ORDER", userId, "MANUAL", null, request);

            return Ok(new ApiResponse<object>(true, "Tạo đơn xuất thành công.", order));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi tạo đơn xuất: {ex.Message}", null));
        }
    }

    /// <summary>
    /// Giữ hàng (Allocation) - Tự động giữ hàng khả dụng, chuyển đơn sang ALLOCATED chống double-selling
    /// </summary>
    [HttpPost("orders/{id}/allocate")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> AllocateOrder(int id)
    {
        var order = await _db.OutboundOrders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy đơn xuất hàng.", null));
        if (order.Status != OutboundStatuses.Pending)
            return BadRequest(new ApiResponse<object>(false, $"Trạng thái không hợp lệ. Đơn xuất phải ở trạng thái PENDING để có thể giữ hàng (Hiện tại: {order.Status}).", null));

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            foreach (var orderItem in order.Items)
            {
                // Tìm vị trí kệ kho (STORAGE) có đủ hàng AVAILABLE để lấy
                var inventories = await _db.Inventories
                    .Include(i => i.Location)
                    .Where(i => i.ProductId == orderItem.ProductId && 
                                i.Status == InventoryStatuses.Available && 
                                i.Location.Type == LocationTypes.Storage)
                    .OrderByDescending(i => i.QtyOnHand - i.QtyAllocated)
                    .ToListAsync();

                int needed = orderItem.Quantity;
                foreach (var inv in inventories)
                {
                    int available = inv.QtyOnHand - inv.QtyAllocated;
                    if (available <= 0) continue;

                    int take = Math.Min(needed, available);
                    inv.QtyAllocated += take;
                    needed -= take;

                    // Lưu vị trí lấy hàng vào order item
                    orderItem.PickedFromLocationId = inv.LocationId;

                    if (needed == 0) break;
                }

                if (needed > 0)
                {
                    return BadRequest(new ApiResponse<object>(false, $"Tồn kho khả dụng của sản phẩm ID {orderItem.ProductId} không đủ để giữ hàng. Cần thêm: {needed}.", null));
                }
            }

            order.Status = OutboundStatuses.Allocated;
            order.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("OutboundOrder", order.Id, "ALLOCATE_ORDER", userId);

            return Ok(new ApiResponse<object>(true, "Giữ hàng (Allocation) thành công chống double-selling.", order));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi Allocation: {ex.Message}", null));
        }
    }

    // ==================== 2. QUẢN LÝ ĐỘI XE & TÀI XẾ (FLEET & DRIVER) ====================

    /// <summary>
    /// Gắn tài xế vào phương tiện xe tải (Driver Assignment)
    /// </summary>
    [HttpPost("fleet/assign")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> AssignDriver([FromBody] CreateDriverAssignmentRequest request)
    {
        var driver = await _db.Users.FindAsync(request.DriverId);
        if (driver == null || driver.Role != UserRoles.Driver || !driver.IsActive)
            return BadRequest(new ApiResponse<object>(false, "Tài xế không tồn tại hoặc không hoạt động.", null));

        var vehicle = await _db.Vehicles.FindAsync(request.VehicleId);
        if (vehicle == null || !vehicle.IsActive || vehicle.Status == VehicleStatuses.Maintenance)
            return BadRequest(new ApiResponse<object>(false, "Xe không khả dụng hoặc đang bảo dưỡng.", null));

        // Hủy bỏ các phiên gán cũ chưa hoàn tất của tài xế/phương tiện này
        var activeAssignments = await _db.DriverAssignments
            .Where(da => da.Status == "ACTIVE" && (da.DriverId == request.DriverId || da.VehicleId == request.VehicleId))
            .ToListAsync();

        foreach (var assignment in activeAssignments)
        {
            assignment.Status = "COMPLETED";
            assignment.UnassignedAt = DateTime.UtcNow;
        }

        var newAssignment = new DriverAssignment
        {
            DriverId = request.DriverId,
            VehicleId = request.VehicleId,
            AssignedAt = DateTime.UtcNow,
            Status = "ACTIVE"
        };

        _db.DriverAssignments.Add(newAssignment);
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("DriverAssignment", newAssignment.Id, "ASSIGN_DRIVER", userId, "MANUAL", null, request);

        return Ok(new ApiResponse<object>(true, "Gán tài xế vào phương tiện thành công.", newAssignment));
    }

    // ==================== 3. AI GHÉP CHUYẾN (SMART DISPATCH & KANBAN) ====================

    /// <summary>
    /// Lấy danh sách kế hoạch ghép chuyến
    /// </summary>
    [HttpGet("dispatch")]
    public async Task<IActionResult> GetDispatchPlans([FromQuery] string? status)
    {
        var query = _db.DispatchPlans
            .Include(d => d.Vehicle)
            .Include(d => d.DriverAssignment)
            .ThenInclude(da => da!.Driver)
            .Include(d => d.Items)
            .ThenInclude(di => di.OutboundOrder)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(d => d.Status == status.ToUpper());

        var plans = await query.ToListAsync();
        return Ok(new ApiResponse<List<DispatchPlan>>(true, null, plans));
    }

    /// <summary>
    /// Tạo kế hoạch ghép chuyến (AI Gom chuyến / Manual)
    /// </summary>
    [HttpPost("dispatch")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> CreateDispatchPlan([FromBody] CreateDispatchPlanRequest request)
    {
        if (await _db.DispatchPlans.AnyAsync(d => d.PlanCode == request.PlanCode))
            return BadRequest(new ApiResponse<object>(false, "Mã chuyến xe đã tồn tại.", null));

        var vehicle = await _db.Vehicles.FindAsync(request.VehicleId);
        if (vehicle == null) return BadRequest(new ApiResponse<object>(false, "Xe không tồn tại.", null));

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var plan = new DispatchPlan
            {
                PlanCode = request.PlanCode,
                VehicleId = request.VehicleId,
                DriverAssignmentId = request.DriverAssignmentId,
                EstimatedDistanceKm = request.EstimatedDistanceKm,
                EstimatedCompletionTime = request.EstimatedCompletionTime,
                Status = DispatchStatuses.Planning,
                CreatedAt = DateTime.UtcNow
            };

            _db.DispatchPlans.Add(plan);
            await _db.SaveChangesAsync();

            decimal totalWeight = 0;
            decimal totalVolume = 0;

            foreach (var orderInput in request.Orders)
            {
                var order = await _db.OutboundOrders.FindAsync(orderInput.OutboundOrderId);
                if (order == null || order.Status != OutboundStatuses.Allocated)
                    return BadRequest(new ApiResponse<object>(false, $"Đơn xuất ID {orderInput.OutboundOrderId} không tồn tại hoặc chưa giữ hàng (Allocated).", null));

                totalWeight += order.TotalWeightKg;
                totalVolume += order.TotalVolumeCm3;

                // Cập nhật quan hệ đơn hàng và kế hoạch
                order.DispatchPlanId = plan.Id;

                var item = new DispatchPlanItem
                {
                    DispatchPlanId = plan.Id,
                    OutboundOrderId = orderInput.OutboundOrderId,
                    DeliverySequence = orderInput.DeliverySequence,
                    LoadingSequence = orderInput.LoadingSequence
                };
                _db.DispatchPlanItems.Add(item);
            }

            // Kiểm tra tải trọng tối đa
            if (totalWeight > vehicle.MaxPayloadKg)
                return BadRequest(new ApiResponse<object>(false, $"Ghép chuyến thất bại. Tổng trọng tải hàng ({totalWeight} kg) vượt quá trọng tải tối đa của xe ({vehicle.MaxPayloadKg} kg).", null));

            // Kiểm tra thể tích tối đa
            decimal totalVolCbm = totalVolume / 1_000_000; // cm³ -> m³
            if (totalVolCbm > vehicle.MaxVolumeCbm)
                return BadRequest(new ApiResponse<object>(false, $"Ghép chuyến thất bại. Tổng thể tích hàng ({totalVolCbm} m³) vượt quá thể tích tối đa của xe ({vehicle.MaxVolumeCbm} m³).", null));

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await _audit.LogAsync("DispatchPlan", plan.Id, "CREATE_DISPATCH", userId, "MANUAL", null, request);

            return Ok(new ApiResponse<object>(true, "Lập kế hoạch ghép chuyến xe thành công.", plan));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi lập chuyến xe: {ex.Message}", null));
        }
    }

    /// <summary>
    /// Kéo thả Kanban: Chuyển đơn xuất từ xe này sang xe khác, tự động tính toán lại tải trọng
    /// </summary>
    [HttpPost("dispatch/kanban-move")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> KanbanMove([FromBody] KanbanMoveRequest request)
    {
        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var sourcePlan = await _db.DispatchPlans
                .Include(p => p.Items)
                .Include(p => p.Vehicle)
                .FirstOrDefaultAsync(p => p.Id == request.CurrentPlanId);

            var targetPlan = await _db.DispatchPlans
                .Include(p => p.Items)
                .Include(p => p.Vehicle)
                .FirstOrDefaultAsync(p => p.Id == request.TargetPlanId);

            var order = await _db.OutboundOrders.FindAsync(request.OutboundOrderId);

            if (sourcePlan == null || targetPlan == null || order == null)
                return NotFound(new ApiResponse<object>(false, "Không tìm thấy Chuyến xe hoặc Đơn xuất phù hợp.", null));

            if (sourcePlan.Status != DispatchStatuses.Planning || targetPlan.Status != DispatchStatuses.Planning)
                return BadRequest(new ApiResponse<object>(false, "Chỉ có thể thay đổi kế hoạch (Kanban) ở trạng thái PLANNING.", null));

            // Xóa khỏi chuyến cũ
            var sourceItem = sourcePlan.Items.FirstOrDefault(i => i.OutboundOrderId == request.OutboundOrderId);
            if (sourceItem != null) _db.DispatchPlanItems.Remove(sourceItem);

            // Tính tổng trọng tải mới của Target Vehicle
            var currentOrders = await _db.OutboundOrders
                .Where(o => o.DispatchPlanId == targetPlan.Id && o.Id != request.OutboundOrderId)
                .ToListAsync();

            decimal newWeight = currentOrders.Sum(o => o.TotalWeightKg) + order.TotalWeightKg;
            decimal newVolume = currentOrders.Sum(o => o.TotalVolumeCm3) + order.TotalVolumeCm3;

            if (newWeight > targetPlan.Vehicle.MaxPayloadKg)
                return BadRequest(new ApiResponse<object>(false, $"Chuyển đổi thất bại. Vượt quá tải trọng tối đa của xe đích ({targetPlan.Vehicle.MaxPayloadKg} kg). Trọng tải mới: {newWeight} kg.", null));

            decimal newVolCbm = newVolume / 1_000_000;
            if (newVolCbm > targetPlan.Vehicle.MaxVolumeCbm)
                return BadRequest(new ApiResponse<object>(false, $"Chuyển đổi thất bại. Vượt quá thể tích tối đa của xe đích ({targetPlan.Vehicle.MaxVolumeCbm} m³). Thể tích mới: {newVolCbm} m³.", null));

            // Cập nhật đơn hàng sang Target Plan
            order.DispatchPlanId = targetPlan.Id;

            // Thêm vào chuyến mới (tạm thời để ở cuối chuỗi sequence)
            var targetSequence = targetPlan.Items.Count > 0 ? targetPlan.Items.Max(i => i.DeliverySequence) + 1 : 1;
            var targetLoadSequence = targetPlan.Items.Count > 0 ? targetPlan.Items.Max(i => i.LoadingSequence) + 1 : 1;

            var newItem = new DispatchPlanItem
            {
                DispatchPlanId = targetPlan.Id,
                OutboundOrderId = request.OutboundOrderId,
                DeliverySequence = targetSequence,
                LoadingSequence = targetLoadSequence
            };
            _db.DispatchPlanItems.Add(newItem);

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await _audit.LogAsync("DispatchPlan", targetPlan.Id, "KANBAN_MOVE_IN", userId, "MANUAL", 
                new { FromPlanId = request.CurrentPlanId }, 
                new { ToPlanId = request.TargetPlanId, OrderId = request.OutboundOrderId });

            return Ok(new ApiResponse<object>(true, "Kéo thả Kanban chuyển đơn hàng thành công, tải trọng xe đích hợp lệ.", null));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi kéo thả Kanban: {ex.Message}", null));
        }
    }

    /// <summary>
    /// Xuất bến (Depart) - Xe rời kho, trừ tồn kho cứng và giải phóng tồn allocated
    /// </summary>
    [HttpPost("dispatch/{id}/depart")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Depart(int id)
    {
        var plan = await _db.DispatchPlans
            .Include(p => p.OutboundOrders)
            .ThenInclude(o => o.Items)
            .Include(p => p.Vehicle)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (plan == null) return NotFound(new ApiResponse<object>(false, "Không tìm thấy Chuyến xe.", null));
        if (plan.Status != DispatchStatuses.Planning && plan.Status != "READY")
            return BadRequest(new ApiResponse<object>(false, "Trạng thái không hợp lệ để xuất bến.", null));

        using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            foreach (var order in plan.OutboundOrders)
            {
                foreach (var orderItem in order.Items)
                {
                    // Lấy tồn kho tại vị trí lấy hàng và giảm
                    var inventory = await _db.Inventories
                        .FirstOrDefaultAsync(i => i.ProductId == orderItem.ProductId && 
                                                    i.LocationId == orderItem.PickedFromLocationId && 
                                                    i.Status == InventoryStatuses.Available);

                    if (inventory != null)
                    {
                        var oldValues = new { inventory.QtyOnHand, inventory.QtyAllocated };

                        inventory.QtyOnHand -= orderItem.Quantity;
                        inventory.QtyAllocated -= orderItem.Quantity;
                        inventory.UpdatedAt = DateTime.UtcNow;

                        // Lưu log biến động thực tế cứng
                        await _audit.LogAsync("Inventory", inventory.Id, "DEPART_SUBTRACT", userId, "MANUAL", 
                            oldValues, new { inventory.QtyOnHand, inventory.QtyAllocated }, 
                            $"Xuất kho cho đơn {order.OrderCode} trong chuyến {plan.PlanCode}");
                    }
                }

                order.Status = OutboundStatuses.Dispatched;
            }

            plan.Status = DispatchStatuses.Departed;
            plan.DepartedAt = DateTime.UtcNow;

            // Đổi trạng thái xe sang InTransit
            plan.Vehicle.Status = VehicleStatuses.InTransit;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await _audit.LogAsync("DispatchPlan", plan.Id, "DEPART_DISPATCH", userId);

            return Ok(new ApiResponse<object>(true, "Đã chốt chuyến xe và xuất bến thành công! Tồn kho cứng đã được trừ.", plan));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return StatusCode(500, new ApiResponse<object>(false, $"Lỗi xuất bến: {ex.Message}", null));
        }
    }

    // ==================== 4. DASHBOARD KPI HIỆU SUẤT TÀI XẾ ====================

    /// <summary>
    /// Lấy báo cáo hiệu suất KPI của tài xế (quãng đường maps + độ chuyên cần đúng giờ)
    /// </summary>
    [HttpGet("kpi/drivers")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> GetDriverKpiReport()
    {
        // Thống kê quãng đường (Estimated_Distance) và tỉ lệ On-time Delivery
        var drivers = await _db.Users
            .Where(u => u.Role == UserRoles.Driver && u.IsActive)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Username,
                TotalTrips = _db.DispatchPlans
                    .Count(dp => dp.DriverAssignment!.DriverId == u.Id && dp.Status == DispatchStatuses.Completed),
                TotalDistanceEstimated = _db.DispatchPlans
                    .Where(dp => dp.DriverAssignment!.DriverId == u.Id && dp.Status == DispatchStatuses.Completed)
                    .Sum(dp => dp.EstimatedDistanceKm ?? 0),
                OnTimeCount = _db.DeliveryProofs
                    .Count(dp => dp.DriverUserId == u.Id && dp.Status == "VERIFIED" && 
                                 dp.VerifiedAt != null && dp.OutboundOrder.DispatchPlan!.EstimatedCompletionTime != null &&
                                 dp.VerifiedAt <= dp.OutboundOrder.DispatchPlan.EstimatedCompletionTime),
                TotalDeliveries = _db.DeliveryProofs
                    .Count(dp => dp.DriverUserId == u.Id && dp.Status == "VERIFIED"),
            })
            .ToListAsync();

        var report = drivers.Select(d => new
        {
            d.Id,
            d.FullName,
            d.Username,
            d.TotalTrips,
            d.TotalDistanceEstimated,
            // Thưởng phụ cấp nhiên liệu theo công thức Km quy đổi
            FuelAllowance = d.TotalDistanceEstimated * 1500, // Ví dụ: 1500 VNĐ / Km
            TotalDeliveries = d.TotalDeliveries,
            OnTimeRate = d.TotalDeliveries > 0 ? (double)d.OnTimeCount / d.TotalDeliveries * 100 : 100.0
        }).ToList();

        return Ok(new ApiResponse<object>(true, "Báo cáo hiệu suất KPI tài xế thành công.", report));
    }
}
