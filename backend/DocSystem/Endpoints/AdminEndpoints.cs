using DocSystem.Models;
using DocSystem.Services;

namespace DocSystem.Endpoints;

public sealed record CreateUserRequest(string Username, string Password);
public sealed record UpdateStatusRequest(string Status);
public sealed record ResetPasswordRequest(string Password);

public static class AdminEndpoints
{
    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/admin/users")
            .RequireAuthorization("AdminOnly");

        group.MapGet("/", async (AccountStore accounts) =>
        {
            var state = await accounts.GetStateAsync();
            return Results.Ok(state.Users.Select(ToDto).ToList());
        });

        group.MapPost("/", async (CreateUserRequest request, AccountStore accounts, UserStore users) =>
        {
            var username = request.Username?.Trim() ?? "";
            if (!Validation.UsernamePattern().IsMatch(username))
                return Results.BadRequest(new { message = "用户名需为 2-32 位字母、数字、下划线、连字符或中文" });
            if (request.Password is null || request.Password.Length < 8)
                return Results.BadRequest(new { message = "密码长度至少 8 位" });

            Account? created = null;
            try
            {
                await accounts.MutateAsync(file =>
                {
                    if (file.Users.Any(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("用户名已存在");
                    created = new Account
                    {
                        UserId = Guid.NewGuid().ToString("N"),
                        Username = username,
                        PasswordHash = PasswordHasher.Hash(request.Password),
                        Role = Roles.User,
                        Status = AccountStatus.Active,
                        TokenVersion = 1,
                        CreatedAt = DateTimeOffset.UtcNow
                    };
                    file.Users.Add(created);
                    return Task.CompletedTask;
                });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status409Conflict);
            }

            users.EnsureUserDirectories(created!.UserId);
            return Results.Created($"/api/admin/users/{created.UserId}", ToDto(created));
        });

        group.MapPut("/{id}/status", async (string id, UpdateStatusRequest request, HttpContext context, AccountStore accounts) =>
        {
            if (!Validation.IsId(id)) return Results.BadRequest(new { message = "用户 ID 格式错误" });
            var currentUserId = context.User.FindFirst("sub")?.Value;
            if (id == currentUserId) return Results.BadRequest(new { message = "不能修改自己的账号状态" });
            if (request.Status != AccountStatus.Active && request.Status != AccountStatus.Disabled)
                return Results.BadRequest(new { message = "状态只能为 Active 或 Disabled" });

            Account? target = null;
            await accounts.MutateAsync(file =>
            {
                target = file.Users.FirstOrDefault(u => u.UserId == id);
                if (target is null) return Task.CompletedTask;
                target.Status = request.Status;
                if (request.Status == AccountStatus.Disabled) target.TokenVersion++;
                return Task.CompletedTask;
            });
            return target is null ? Results.NotFound() : Results.Ok(ToDto(target));
        });

        group.MapPut("/{id}/password", async (string id, ResetPasswordRequest request, AccountStore accounts) =>
        {
            if (!Validation.IsId(id)) return Results.BadRequest(new { message = "用户 ID 格式错误" });
            if (request.Password is null || request.Password.Length < 8)
                return Results.BadRequest(new { message = "密码长度至少 8 位" });

            Account? target = null;
            await accounts.MutateAsync(file =>
            {
                target = file.Users.FirstOrDefault(u => u.UserId == id);
                if (target is null) return Task.CompletedTask;
                target.PasswordHash = PasswordHasher.Hash(request.Password);
                target.TokenVersion++;
                return Task.CompletedTask;
            });
            return target is null ? Results.NotFound() : Results.Ok(ToDto(target));
        });

        group.MapDelete("/{id}", async (string id, HttpContext context, AccountStore accounts, AppPaths paths, ILogger<Program> logger) =>
        {
            if (!Validation.IsId(id)) return Results.BadRequest(new { message = "用户 ID 格式错误" });
            if (id == context.User.FindFirst("sub")?.Value)
                return Results.BadRequest(new { message = "不能删除自己的账号" });

            var removed = false;
            await accounts.MutateAsync(file =>
            {
                var target = file.Users.FirstOrDefault(u => u.UserId == id);
                if (target is null || target.IsAdmin) return Task.CompletedTask;
                file.Users.Remove(target);
                removed = true;
                return Task.CompletedTask;
            });
            if (!removed) return Results.NotFound();

            try { Directory.Delete(paths.UserRoot(id), recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "删除用户目录失败，待后台清理：{userId}", id);
            }
            return Results.NoContent();
        });

        return group;
    }

    private static object ToDto(Account account) => new
    {
        account.UserId,
        account.Username,
        account.Role,
        account.Status,
        account.TokenVersion,
        account.CreatedAt,
        account.LastLoginAt
    };
}
