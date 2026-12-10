using DocSystem.Models;
using DocSystem.Services;

namespace DocSystem.Endpoints;

public sealed record InitRequest(string Username, string Password);
public sealed record LoginRequest(string Username, string Password);
public sealed record LogoutResponse(bool Ok = true);

public static class SystemEndpoints
{
    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/system");

        group.MapGet("/status", async (AccountStore accounts) =>
            Results.Ok(new { initialized = await accounts.IsInitializedAsync() }));

        group.MapPost("/init", async (InitRequest request, AccountStore accounts) =>
        {
            if (await accounts.IsInitializedAsync())
                return Results.Forbid();

            var username = request.Username?.Trim() ?? "";
            if (!Validation.UsernamePattern().IsMatch(username))
                return Results.BadRequest(new { message = "用户名需为 2-32 位字母、数字、下划线、连字符或中文" });
            if (request.Password is null || request.Password.Length < 8)
                return Results.BadRequest(new { message = "密码长度至少 8 位" });

            var created = await accounts.InitializeAdminAsync(username, PasswordHasher.Hash(request.Password));
            return created
                ? Results.Ok(new { initialized = true, username })
                : Results.Forbid();
        });

        return group;
    }
}
