using System.Security.Cryptography;
using DocSystem.Services;

namespace DocSystem.Endpoints;

public static class CryptoEndpoints
{
    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/crypto");

        group.MapGet("/public-key", (CryptoService crypto) =>
            Results.Ok(new { keyId = crypto.KeyId, publicKey = crypto.PublicKeyPem }));

        group.MapPost("/session", (SessionRequest request, HttpContext context, CryptoService crypto) =>
        {
            if (!string.Equals(request.KeyId, crypto.KeyId, StringComparison.Ordinal))
                return Results.BadRequest(new { message = "公钥已更新，请重新获取" });

            byte[] key;
            try
            {
                key = crypto.DecryptSessionKey(request.EncryptedKey);
            }
            catch (CryptographicException)
            {
                return Results.BadRequest(new { message = "会话密钥无效" });
            }

            var sessionId = crypto.CreateSession(key);
            context.Items[EncryptionMiddleware.SessionKeyItem] = key;
            return Results.Ok(new { sessionId });
        });

        return group;
    }

    public sealed record SessionRequest(string KeyId, string EncryptedKey);
}
