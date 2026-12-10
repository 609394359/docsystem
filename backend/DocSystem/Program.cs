using System.Text.Json;
using DocSystem;
using DocSystem.Endpoints;
using DocSystem.Models;
using DocSystem.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<AppPaths>();
builder.Services.AddSingleton<AtomicFileStorage>();
builder.Services.AddSingleton<AccountStore>();
builder.Services.AddSingleton<UserStore>();
builder.Services.AddSingleton<AuthTokens>();
builder.Services.AddSingleton<CryptoService>();
builder.Services.AddHostedService<CleanupWorker>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = AuthTokens.BuildValidationParameters(builder.Configuration);
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (string.IsNullOrEmpty(context.Token) &&
                    context.Request.Cookies.TryGetValue(AuthCookies.Token, out var cookie))
                    context.Token = cookie;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
    options.AddPolicy("AdminOnly", policy => policy.RequireClaim("role", Roles.Admin)));

var app = builder.Build();

app.Use(async (context, next) =>
{
    try { await next(); }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "请求处理失败：{method} {path}", context.Request.Method, context.Request.Path);
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            // /api 交互不允许明文响应体；兜底异常只保留状态码。
            context.Response.ContentLength = 0;
        }
        else
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = "服务器内部错误" }, JsonOpts.Options);
        }
    }
});

app.UseMiddleware<EncryptionMiddleware>();
app.UseAuthentication();
app.UseMiddleware<InitGateMiddleware>();
app.UseAuthorization();
app.UseMiddleware<SessionValidationMiddleware>();
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");
CryptoEndpoints.Map(api);
SystemEndpoints.Map(api);
AuthEndpoints.Map(api);
AdminEndpoints.Map(api);
TreeEndpoints.Map(api);
DocEndpoints.Map(api);
AssetEndpoints.Map(api);

app.Map("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

// 运维兜底：环境变量覆盖重置 Admin 密码并递增 tokenVersion
using (var scope = app.Services.CreateScope())
{
    var accounts = scope.ServiceProvider.GetRequiredService<AccountStore>();
    var resetPassword = Environment.GetEnvironmentVariable("RESET_ADMIN_PASSWORD");
    if (!string.IsNullOrWhiteSpace(resetPassword))
    {
        if (resetPassword.Length < 8) app.Logger.LogWarning("RESET_ADMIN_PASSWORD 长度不足 8 位，已忽略");
        else
        {
            await accounts.MutateAsync(file =>
            {
                var admin = file.Users.FirstOrDefault(u => u.Role == Roles.Admin);
                if (admin is not null)
                {
                    admin.PasswordHash = PasswordHasher.Hash(resetPassword);
                    admin.TokenVersion++;
                    app.Logger.LogInformation("已通过环境变量重置 Admin 密码");
                }
                return Task.CompletedTask;
            });
        }
    }
}

app.Run();
