using System.Text.Json;
using DocSystem.Models;
using DocSystem.Endpoints;

namespace DocSystem.Services;

/// <summary>未初始化门禁：仅 status/init/login 可用，其余 API 返回 428。</summary>
public sealed class InitGateMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AccountStore accounts)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api") &&
            !ApiRoutes.PublicPaths.Any(p => path.StartsWithSegments(p)) &&
            !await accounts.IsInitializedAsync())
        {
            context.Response.StatusCode = StatusCodes.Status428PreconditionRequired;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = "系统尚未初始化" }, JsonOpts.Options);
            return;
        }
        await next(context);
    }
}

/// <summary>每次请求核对账号状态与 tokenVersion，并校验基于 Cookie 的写请求 CSRF。</summary>
public sealed class SessionValidationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AccountStore accounts)
    {
        var path = context.Request.Path;
        var exempt = !path.StartsWithSegments("/api") || ApiRoutes.PublicPaths.Any(p => path.StartsWithSegments(p));
        if (exempt || context.User.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        var userId = context.User.FindFirst("sub")?.Value;
        var tvRaw = context.User.FindFirst("tv")?.Value;
        var account = userId is null ? null : await accounts.GetByIdAsync(userId);
        if (account is null || account.Status != AccountStatus.Active ||
            !long.TryParse(tvRaw, out var tv) || tv != account.TokenVersion)
        {
            await WriteUnauthorizedAsync(context);
            return;
        }

        var viaCookie = !context.Request.Headers.ContainsKey("Authorization") &&
                        context.Request.Cookies.ContainsKey(AuthCookies.Token);
        if (viaCookie && !HttpMethods.IsGet(context.Request.Method) &&
            !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
        {
            var header = context.Request.Headers["X-CSRF-Token"].ToString();
            var cookie = context.Request.Cookies[AuthCookies.Csrf];
            if (string.IsNullOrEmpty(cookie) || !string.Equals(header, cookie, StringComparison.Ordinal))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new { message = "CSRF 校验失败" }, JsonOpts.Options);
                return;
            }
        }

        await next(context);
    }

    private static async Task WriteUnauthorizedAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { message = "会话已失效，请重新登录" }, JsonOpts.Options);
    }
}
