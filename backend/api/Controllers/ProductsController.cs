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
public class ProductsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public ProductsController(AppDbContext db, AuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    /// <summary>Danh sách sản phẩm (có phân trang & tìm kiếm).</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var query = _db.Products.AsNoTracking().Where(p => p.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(p => p.Name.Contains(search) || p.SKU.Contains(search) || (p.Barcode != null && p.Barcode.Contains(search)));

        var total = await query.CountAsync();
        var products = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new ProductDto(p.Id, p.SKU, p.Name, p.Description, p.Category,
                p.WeightKg, p.LengthCm, p.WidthCm, p.HeightCm, p.LengthCm * p.WidthCm * p.HeightCm,
                p.Barcode, p.IsActive, p.CreatedAt))
            .ToListAsync();

        return Ok(new PagedResponse<List<ProductDto>>(true, total, page, pageSize, products));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var p = await _db.Products.FindAsync(id);
        if (p == null) return NotFound(new ApiResponse<object>(false, "Sản phẩm không tồn tại.", null));

        return Ok(new ApiResponse<ProductDto>(true, null,
            new ProductDto(p.Id, p.SKU, p.Name, p.Description, p.Category,
                p.WeightKg, p.LengthCm, p.WidthCm, p.HeightCm, p.VolumeCm3, p.Barcode, p.IsActive, p.CreatedAt)));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Create([FromBody] CreateProductRequest request)
    {
        if (await _db.Products.AnyAsync(p => p.SKU == request.SKU))
            return BadRequest(new ApiResponse<object>(false, "SKU đã tồn tại.", null));

        var product = new Product
        {
            SKU = request.SKU,
            Name = request.Name,
            Description = request.Description,
            Category = request.Category,
            WeightKg = request.WeightKg,
            LengthCm = request.LengthCm,
            WidthCm = request.WidthCm,
            HeightCm = request.HeightCm,
            Barcode = request.Barcode
        };

        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Product", product.Id, "CREATE", userId, "MANUAL", null, request);

        return CreatedAtAction(nameof(GetById), new { id = product.Id },
            new ApiResponse<ProductDto>(true, "Tạo sản phẩm thành công.",
                new ProductDto(product.Id, product.SKU, product.Name, product.Description, product.Category,
                    product.WeightKg, product.LengthCm, product.WidthCm, product.HeightCm, product.VolumeCm3,
                    product.Barcode, product.IsActive, product.CreatedAt)));
    }

    [HttpPut("{id}")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Manager}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductRequest request)
    {
        var product = await _db.Products.FindAsync(id);
        if (product == null) return NotFound(new ApiResponse<object>(false, "Sản phẩm không tồn tại.", null));

        var oldValues = new { product.Name, product.Description, product.WeightKg };

        if (request.Name != null) product.Name = request.Name;
        if (request.Description != null) product.Description = request.Description;
        if (request.Category != null) product.Category = request.Category;
        if (request.WeightKg.HasValue) product.WeightKg = request.WeightKg.Value;
        if (request.LengthCm.HasValue) product.LengthCm = request.LengthCm.Value;
        if (request.WidthCm.HasValue) product.WidthCm = request.WidthCm.Value;
        if (request.HeightCm.HasValue) product.HeightCm = request.HeightCm.Value;
        if (request.Barcode != null) product.Barcode = request.Barcode;
        if (request.IsActive.HasValue) product.IsActive = request.IsActive.Value;
        product.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Product", id, "UPDATE", userId, "MANUAL", oldValues, request);

        return Ok(new ApiResponse<ProductDto>(true, "Cập nhật thành công.",
            new ProductDto(product.Id, product.SKU, product.Name, product.Description, product.Category,
                product.WeightKg, product.LengthCm, product.WidthCm, product.HeightCm, product.VolumeCm3,
                product.Barcode, product.IsActive, product.CreatedAt)));
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var product = await _db.Products.FindAsync(id);
        if (product == null) return NotFound(new ApiResponse<object>(false, "Sản phẩm không tồn tại.", null));

        product.IsActive = false; // Soft delete
        product.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await _audit.LogAsync("Product", id, "SOFT_DELETE", userId, "MANUAL");

        return Ok(new ApiResponse<object>(true, "Đã xóa sản phẩm.", null));
    }
}
