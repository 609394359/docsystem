using System.Security.Cryptography;
using DocSystem.Models;
using DocSystem.Services;

namespace DocSystem.Endpoints;

public static class AuthEndpoints
{
    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/auth");

        group.MapPost("/login", async (
            LoginRequest request,
            HttpContext context,
            AccountStore accounts,
            AuthTokens tokens) =>
        {
            var username = request.Username?.Trim() ?? "";
            var account = await accounts.GetByUsernameAsync(username);
            if (account is null || !PasswordHasher.Verify(request.Password ?? "", account.PasswordHash))
                return Results.Unauthorized();
            if (account.Status != AccountStatus.Active)
                return Results.Json(new { message = "账号已被禁用" }, statusCode: StatusCodes.Status403Forbidden);

            Account? updated = account;
            await accounts.MutateAsync(file =>
            {
                var target = file.Users.FirstOrDefault(u => u.UserId == account.UserId);
                if (target is not null) target.LastLoginAt = DateTimeOffset.UtcNow;
                updated = target;
                return Task.CompletedTask;
            });

            var token = tokens.Create(updated!, TimeSpan.FromHours(12));
            var csrf = RandomNumberGenerator.GetHexString(32);
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = context.Request.IsHttps,
                Path = "/",
                MaxAge = TimeSpan.FromHours(12)
            };
            context.Response.Cookies.Append(AuthCookies.Token, token, cookieOptions);
            context.Response.Cookies.Append(AuthCookies.Csrf, csrf, new CookieOptions
            {
                HttpOnly = false,
                SameSite = SameSiteMode.Strict,
                Secure = context.Request.IsHttps,
                Path = "/",
                MaxAge = TimeSpan.FromHours(12)
            });

            return Results.Ok(new
            {
                token,
                csrfToken = csrf,
                user = new { updated!.UserId, updated.Username, updated.Role }
            });
        });

        group.MapPost("/logout", (HttpContext context) =>
        {
            context.Response.Cookies.Delete(AuthCookies.Token, new CookieOptions { Path = "/", SameSite = SameSiteMode.Strict });
            context.Response.Cookies.Delete(AuthCookies.Csrf, new CookieOptions { Path = "/", SameSite = SameSiteMode.Strict });
            return Results.Ok(new LogoutResponse());
        });

        return group;
    }
}
