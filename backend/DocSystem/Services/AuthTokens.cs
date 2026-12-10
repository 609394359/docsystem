using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DocSystem.Models;
using Microsoft.IdentityModel.Tokens;

namespace DocSystem.Services;

public sealed class AuthTokens
{
    private readonly SymmetricSecurityKey _key;
    private readonly JwtSecurityTokenHandler _handler = new();

    public AuthTokens(IConfiguration configuration)
    {
        var secret = configuration["JWT_SECRET"] ?? Environment.GetEnvironmentVariable("JWT_SECRET");
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            throw new InvalidOperationException("JWT_SECRET 必须配置且长度不少于 32 个字符");
        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
    }

    public string Create(Account account, TimeSpan lifetime)
    {
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(
            issuer: "docsystem",
            audience: "docsystem-web",
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, account.UserId),
                new Claim("name", account.Username),
                new Claim("role", account.Role),
                new Claim("tv", account.TokenVersion.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
            ],
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: new SigningCredentials(_key, SecurityAlgorithms.HmacSha256));
        return _handler.WriteToken(token);
    }

    public static TokenValidationParameters BuildValidationParameters(IConfiguration configuration)
    {
        var secret = configuration["JWT_SECRET"] ?? Environment.GetEnvironmentVariable("JWT_SECRET");
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            throw new InvalidOperationException("JWT_SECRET 必须配置且长度不少于 32 个字符");
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "docsystem",
            ValidateAudience = true,
            ValidAudience = "docsystem-web",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = "name",
            RoleClaimType = "role"
        };
    }
}
