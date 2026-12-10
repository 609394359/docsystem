using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocSystem.Models;

namespace DocSystem.Services;

/// <summary>解密 /api 请求体、加密 /api 响应体；公钥与会话协商接口例外。</summary>
public sealed class EncryptionMiddleware(RequestDelegate next, ILogger<EncryptionMiddleware> logger)
{
    public const string SessionKeyItem = "EncSessionKey";
    public const string SessionHeader = "X-Enc-Session";
    public const string EncryptedHeader = "X-Enc";
    public const string InvalidHeader = "X-Enc-Session-Invalid";
    private const int InvalidSessionStatus = 460;

    public async Task InvokeAsync(HttpContext context, CryptoService crypto)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api") ||
            path.StartsWithSegments("/api/crypto/public-key"))
        {
            await next(context);
            return;
        }

        var isSessionEndpoint = path.StartsWithSegments("/api/crypto/session");
        byte[]? key = null;

        if (!isSessionEndpoint)
        {
            var sessionId = context.Request.Headers[SessionHeader].ToString();
            if (string.IsNullOrWhiteSpace(sessionId) || !crypto.TryGetSession(sessionId, out var cached))
            {
                context.Response.StatusCode = InvalidSessionStatus;
                context.Response.Headers[InvalidHeader] = "1";
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new { message = "加密会话缺失或已过期" }, JsonOpts.Options);
                return;
            }
            key = cached;

            if (context.Request.ContentLength is > 0 && !await TryDecryptRequestBodyAsync(context, key))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new { message = "加密请求数据无效" }, JsonOpts.Options);
                return;
            }
        }

        var originalBody = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "请求处理失败：{method} {path}", context.Request.Method, context.Request.Path);
            buffer.SetLength(0);
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await buffer.WriteAsync(Encoding.UTF8.GetBytes("{\"message\":\"服务器内部错误\"}"));
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        if (context.Response.StatusCode is StatusCodes.Status204NoContent or StatusCodes.Status304NotModified)
        {
            await originalBody.WriteAsync(buffer.ToArray());
            return;
        }

        var responseKey = context.Items.TryGetValue(SessionKeyItem, out var item) && item is byte[] established
            ? established
            : key;
        if (responseKey is null)
        {
            await originalBody.WriteAsync(buffer.ToArray());
            return;
        }

        var plaintext = buffer.Length == 0 ? Encoding.UTF8.GetBytes("{}") : buffer.ToArray();
        var envelope = CryptoService.ToEnvelope(plaintext, responseKey);

        context.Response.Headers.Remove("Content-Length");
        context.Response.Headers.Remove("Content-Type");
        context.Response.Headers[EncryptedHeader] = "1";
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(envelope);
    }

    private static async Task<bool> TryDecryptRequestBodyAsync(HttpContext context, byte[] key)
    {
        try
        {
            context.Request.EnableBuffering();
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
            var raw = await reader.ReadToEndAsync();
            context.Request.Body.Position = 0;
            if (string.IsNullOrWhiteSpace(raw)) return true;

            using var document = JsonDocument.Parse(raw);
            if (!document.RootElement.TryGetProperty("payload", out var payloadElement)) return false;
            var payload = payloadElement.GetString();
            if (string.IsNullOrWhiteSpace(payload)) return false;

            var plaintext = CryptoService.Decrypt(payload, key);
            context.Request.Body = new MemoryStream(plaintext);
            context.Request.ContentLength = plaintext.Length;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException)
        {
            return false;
        }
    }
}
