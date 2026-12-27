using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EnterpriseOps.Application.Common;
using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Entities;
using EnterpriseOps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace EnterpriseOps.Infrastructure.Auth;

public class JwtOptions
{
    public string Issuer { get; set; } = "enterprise-ops";
    public string Audience { get; set; } = "enterprise-ops-web";
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 30;
    public int RefreshTokenDays { get; set; } = 7;
}

public class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _current;
    private readonly JwtOptions _jwt;
    private readonly PasswordHasher<AppUser> _hasher = new();

    public AuthService(AppDbContext db, ICurrentUser current, IOptions<JwtOptions> jwt)
    {
        _db = db;
        _current = current;
        _jwt = jwt.Value;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user == null || !user.IsActive ||
            _hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password ?? "") == PasswordVerificationResult.Failed)
        {
            throw new AuthException("Email or password is incorrect.");
        }

        user.LastLoginAt = DateTime.UtcNow;
        var response = await IssueAsync(user, ct);
        _db.AuditEntries.Add(new AuditEntry
        {
            Id = Guid.NewGuid(),
            TenantId = user.TenantId,
            Actor = user.DisplayName,
            Action = "auth.login",
            Entity = "User",
            EntityRef = user.Email,
            Detail = "Signed in",
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
        return response;
    }

    public async Task<AuthResponse> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = Hash(refreshToken ?? "");
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored == null || !stored.IsActive(DateTime.UtcNow))
            throw new AuthException("Refresh token is invalid or expired.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId && u.IsActive, ct)
            ?? throw new AuthException("User is no longer active.");

        // Rotate: the old token is revoked and points at its replacement.
        var response = await IssueAsync(user, ct, rotated: stored);
        await _db.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = Hash(refreshToken ?? "");
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored != null && stored.RevokedAt == null)
        {
            stored.RevokedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task<UserDto> MeAsync(CancellationToken ct = default)
    {
        if (!_current.IsAuthenticated) throw new AuthException("Not signed in.");
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == _current.UserId, ct)
            ?? throw new AuthException("User not found.");
        return await ToDtoAsync(user, ct);
    }

    private async Task<AuthResponse> IssueAsync(AppUser user, CancellationToken ct, RefreshToken? rotated = null)
    {
        var expires = DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes);
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == user.TenantId, ct);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("tenant_id", user.TenantId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));
        var token = new JwtSecurityToken(_jwt.Issuer, _jwt.Audience, claims,
            expires: expires, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        var access = new JwtSecurityTokenHandler().WriteToken(token);

        var refresh = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var refreshHash = Hash(refresh);
        _db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(_jwt.RefreshTokenDays)
        });

        if (rotated != null)
        {
            rotated.RevokedAt = DateTime.UtcNow;
            rotated.ReplacedByHash = refreshHash;
        }

        var dto = new UserDto(user.Id, user.Email, user.DisplayName, user.Role.ToString(), user.TenantId, tenant.Name);
        return new AuthResponse(access, refresh, expires, dto);
    }

    private async Task<UserDto> ToDtoAsync(AppUser user, CancellationToken ct)
    {
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == user.TenantId, ct);
        return new UserDto(user.Id, user.Email, user.DisplayName, user.Role.ToString(), user.TenantId, tenant.Name);
    }

    public string HashPassword(AppUser user, string password) => _hasher.HashPassword(user, password);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
