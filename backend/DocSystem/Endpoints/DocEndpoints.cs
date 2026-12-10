using DocSystem.Models;
using DocSystem.Services;

namespace DocSystem.Endpoints;

public sealed record SaveDocRequest(string Content, long ExpectedDocVersion);

public static class DocEndpoints
{
    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/docs").RequireAuthorization();

        group.MapGet("/{nodeId}", async (string nodeId, HttpContext context, UserStore store) =>
        {
            var userId = TreeEndpoints.CurrentUserId(context);
            if (!Validation.IsId(nodeId)) return Results.BadRequest(new { message = "文档 ID 格式错误" });

            var index = await store.ReadIndexAsync(userId);
            var node = index.Nodes.FirstOrDefault(n => n.NodeId == nodeId && n.Type == NodeTypes.Document);
            if (node is null) return Results.NotFound();
            var content = await store.ReadDocAsync(userId, nodeId) ?? "";
            return Results.Ok(new
            {
                nodeId,
                node.Title,
                content,
                docVersion = node.DocVersion ?? 1,
                node.UpdatedAt
            });
        });

        group.MapPut("/{nodeId}", async (string nodeId, SaveDocRequest request, HttpContext context, UserStore store) =>
        {
            var userId = TreeEndpoints.CurrentUserId(context);
            if (!Validation.IsId(nodeId)) return Results.BadRequest(new { message = "文档 ID 格式错误" });
            if (request.Content is null) return Results.BadRequest(new { message = "content 不能为空" });

            var gate = store.UserGate(userId);
            await gate.WaitAsync();
            try
            {
                var index = await store.ReadIndexAsync(userId);
                var node = index.Nodes.FirstOrDefault(n => n.NodeId == nodeId && n.Type == NodeTypes.Document);
                if (node is null) return Results.NotFound();

                var currentVersion = node.DocVersion ?? 1;
                if (request.ExpectedDocVersion != currentVersion)
                {
                    var currentContent = await store.ReadDocAsync(userId, nodeId) ?? "";
                    return Results.Json(new
                    {
                        message = "文档已被其他会话更新",
                        docVersion = currentVersion,
                        content = currentContent,
                        node.UpdatedAt
                    }, statusCode: StatusCodes.Status409Conflict);
                }

                var previous = await store.ReadDocAsync(userId, nodeId) ?? "";
                await store.WriteDocAsync(userId, nodeId, request.Content);
                node.DocVersion = currentVersion + 1;
                node.UpdatedAt = DateTimeOffset.UtcNow;
                try
                {
                    await store.WriteIndexAsync(userId, index);
                }
                catch
                {
                    await store.WriteDocAsync(userId, nodeId, previous);
                    throw;
                }
                return Results.Ok(new { nodeId, docVersion = node.DocVersion.Value, node.UpdatedAt });
            }
            finally { gate.Release(); }
        });

        return group;
    }
}
