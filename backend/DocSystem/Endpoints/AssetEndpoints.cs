using DocSystem.Services;

namespace DocSystem.Endpoints;

public static class AssetEndpoints
{
    private static readonly Dictionary<string, string> ContentTypes = new()
    {
        ["jpg"] = "image/jpeg",
        ["png"] = "image/png",
        ["gif"] = "image/gif",
        ["webp"] = "image/webp"
    };

    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/assets").RequireAuthorization();

        // 文件字节经加密 JSON 提交，避免 multipart 明文传输
        group.MapPost("/upload", async (UploadImageRequest request, HttpContext context, AppPaths paths, AtomicFileStorage storage) =>
        {
            var userId = TreeEndpoints.CurrentUserId(context);
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(request.Data);
            }
            catch (FormatException)
            {
                return Results.BadRequest(new { message = "图片数据格式错误" });
            }
            if (bytes.Length == 0) return Results.BadRequest(new { message = "未上传文件" });
            if (bytes.Length > 5L * 1024 * 1024)
                return Results.BadRequest(new { message = "图片大小不能超过 5MB" });

            var head = new byte[12];
            Array.Copy(bytes, head, Math.Min(bytes.Length, head.Length));
            var ext = DetectExtension(head);
            if (ext is null)
                return Results.BadRequest(new { message = "仅支持 jpeg、png、gif、webp 格式" });

            var fileName = $"{Guid.NewGuid():N}.{ext}";
            Directory.CreateDirectory(paths.AssetsDir(userId));
            await storage.WriteBytesAsync(Path.Combine(paths.AssetsDir(userId), fileName), bytes);
            return Results.Ok(new { url = $"/api/assets/{fileName}" });
        });

        // 图片内容以加密 JSON 返回，前端解密后生成 Blob URL 渲染
        group.MapGet("/{fileName}", async (string fileName, HttpContext context, AppPaths paths) =>
        {
            var userId = TreeEndpoints.CurrentUserId(context);
            if (!Validation.AssetNamePattern().IsMatch(fileName))
                return Results.BadRequest(new { message = "资源名称格式错误" });

            var path = Path.Combine(paths.AssetsDir(userId), fileName);
            if (!File.Exists(path)) return Results.NotFound();

            var ext = Path.GetExtension(fileName)[1..];
            var bytes = await File.ReadAllBytesAsync(path);
            context.Response.Headers.CacheControl = "private, no-store";
            return Results.Json(new { contentType = ContentTypes[ext], data = Convert.ToBase64String(bytes) });
        });

        return group;
    }

    public sealed record UploadImageRequest(string FileName, string ContentType, string Data);

    private static string? DetectExtension(byte[] head)
    {
        if (head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return "jpg";
        if (head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47 &&
            head[4] == 0x0D && head[5] == 0x0A && head[6] == 0x1A && head[7] == 0x0A) return "png";
        if (head[0] == (byte)'G' && head[1] == (byte)'I' && head[2] == (byte)'F' &&
            head[3] == (byte)'8' && (head[4] == (byte)'7' || head[4] == (byte)'9') && head[5] == (byte)'a') return "gif";
        if (head[0] == (byte)'R' && head[1] == (byte)'I' && head[2] == (byte)'F' && head[3] == (byte)'F' &&
            head[8] == (byte)'W' && head[9] == (byte)'E' && head[10] == (byte)'B' && head[11] == (byte)'P') return "webp";
        return null;
    }
}
