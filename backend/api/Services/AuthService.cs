using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using api.Data;
using api.DTOs;
using api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace api.Services;

public class AuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public AuthService(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<ApiResponse<AuthResponse>> LoginAsync(LoginRequest request)
    {
        var user = await _db.Users
            .FirstOrDefaultAsync(u => u.Username == request.Username && u.IsActive);

        if (user == null || !VerifyPassword(request.Password, user.PasswordHash))
            return new ApiResponse<AuthResponse>(false, "Tên đăng nhập hoặc mật khẩu không đúng.", null);

        var token = GenerateJwtToken(user);
        var response = new AuthResponse(user.Id, user.FullName, user.Email, user.Username, user.Role, token);

        return new ApiResponse<AuthResponse>(true, null, response);
    }

    public async Task<ApiResponse<AuthResponse>> RegisterAsync(RegisterRequest request)
    {
        // Kiểm tra username đã tồn tại
        if (await _db.Users.AnyAsync(u => u.Username == request.Username))
            return new ApiResponse<AuthResponse>(false, "Username đã tồn tại.", null);

        if (await _db.Users.AnyAsync(u => u.Email == request.Email))
            return new ApiResponse<AuthResponse>(false, "Email đã tồn tại.", null);

        // Validate role
        var validRoles = new[] { UserRoles.Admin, UserRoles.Manager, UserRoles.Driver };
        if (!validRoles.Contains(request.Role))
            return new ApiResponse<AuthResponse>(false, $"Role không hợp lệ. Chỉ chấp nhận: {string.Join(", ", validRoles)}", null);

        var user = new User
        {
            FullName = request.FullName,
            Email = request.Email,
            Username = request.Username,
            PasswordHash = HashPassword(request.Password),
            Role = request.Role,
            Phone = request.Phone,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var token = GenerateJwtToken(user);
        var response = new AuthResponse(user.Id, user.FullName, user.Email, user.Username, user.Role, token);

        return new ApiResponse<AuthResponse>(true, "Đăng ký thành công.", response);
    }

    // === Password Hashing (PBKDF2) ===
    public static string HashPassword(string password)
    {
        using var rng = RandomNumberGenerator.Create();
        var salt = new byte[16];
        rng.GetBytes(salt);

        var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 100_000, HashAlgorithmName.SHA256);
        var hash = pbkdf2.GetBytes(32);

        var combined = new byte[48];
        Array.Copy(salt, 0, combined, 0, 16);
        Array.Copy(hash, 0, combined, 16, 32);

        return Convert.ToBase64String(combined);
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        var combined = Convert.FromBase64String(storedHash);
        var salt = new byte[16];
        Array.Copy(combined, 0, salt, 0, 16);

        var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 100_000, HashAlgorithmName.SHA256);
        var hash = pbkdf2.GetBytes(32);

        for (int i = 0; i < 32; i++)
        {
            if (combined[i + 16] != hash[i]) return false;
        }
        return true;
    }

    // === JWT Token Generation ===
    private string GenerateJwtToken(User user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
            _config["Jwt:Key"] ?? "WMS-L-SuperSecret-Key-2026-Minimum-32-Chars!!"));

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("FullName", user.FullName)
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "WMS-L",
            audience: _config["Jwt:Audience"] ?? "WMS-L-Client",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
