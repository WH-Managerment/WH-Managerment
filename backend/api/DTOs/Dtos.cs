namespace api.DTOs;

// ==================== AUTH ====================
public record LoginRequest(string Username, string Password);
public record RegisterRequest(string FullName, string Email, string Username, string Password, string Role, string? Phone);
public record AuthResponse(int Id, string FullName, string Email, string Username, string Role, string Token);

// ==================== USER ====================
public record UserDto(int Id, string FullName, string Email, string Username, string Role, string? Phone, bool IsActive, DateTime CreatedAt);
public record UpdateUserRequest(string? FullName, string? Email, string? Phone, string? Role, bool? IsActive);

// ==================== PRODUCT ====================
public record ProductDto(int Id, string SKU, string Name, string? Description, string? Category,
    decimal WeightKg, decimal LengthCm, decimal WidthCm, decimal HeightCm, decimal VolumeCm3,
    string? Barcode, bool IsActive, DateTime CreatedAt);
public record CreateProductRequest(string SKU, string Name, string? Description, string? Category,
    decimal WeightKg, decimal LengthCm, decimal WidthCm, decimal HeightCm, string? Barcode);
public record UpdateProductRequest(string? Name, string? Description, string? Category,
    decimal? WeightKg, decimal? LengthCm, decimal? WidthCm, decimal? HeightCm, string? Barcode, bool? IsActive);

// ==================== LOCATION ====================
public record LocationDto(int Id, string Code, string? Zone, string? Aisle, string? Shelf, string? Bin, string Type, bool IsActive, DateTime CreatedAt);
public record CreateLocationRequest(string Code, string? Zone, string? Aisle, string? Shelf, string? Bin, string Type);
public record UpdateLocationRequest(string? Zone, string? Aisle, string? Shelf, string? Bin, string? Type, bool? IsActive);

// ==================== VEHICLE ====================
public record VehicleDto(int Id, string LicensePlate, string? Model, string? Brand,
    decimal MaxPayloadKg, decimal MaxVolumeCbm, string Status, bool IsActive, DateTime CreatedAt);
public record CreateVehicleRequest(string LicensePlate, string? Model, string? Brand,
    decimal MaxPayloadKg, decimal MaxVolumeCbm);
public record UpdateVehicleRequest(string? Model, string? Brand, decimal? MaxPayloadKg,
    decimal? MaxVolumeCbm, string? Status, bool? IsActive);

// ==================== INVENTORY ====================
public record InventoryDto(int Id, int ProductId, string ProductName, string ProductSKU,
    int LocationId, string LocationCode, int QtyOnHand, int QtyAllocated, int QtyAvailable, string Status);

// ==================== DRIVER ASSIGNMENT ====================
public record DriverAssignmentDto(int Id, int DriverId, string DriverName, int VehicleId,
    string VehiclePlate, DateTime AssignedAt, DateTime? UnassignedAt, string Status);
public record CreateDriverAssignmentRequest(int DriverId, int VehicleId);

// ==================== COMMON ====================
public record ApiResponse<T>(bool Success, string? Message, T? Data);
public record PagedResponse<T>(bool Success, int TotalCount, int Page, int PageSize, T Data);
