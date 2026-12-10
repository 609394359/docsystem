using DocSystem.Models;
using DocSystem.Services;

namespace DocSystem.Endpoints;

public sealed record CreateNodeRequest(string Type, string? ParentId, string Title, long? ExpectedRevision = null);
public sealed record PatchNodeRequest(string? Title, string? TargetParentId, long? ExpectedRevision = null, bool MoveToRoot = false);

public static class TreeEndpoints
{
    public static RouteGroupBuilder Map(RouteGroupBuilder api)
    {
        var tree = api.MapGroup("/tree").RequireAuthorization();
        var nodes = api.MapGroup("/nodes").RequireAuthorization();

        tree.MapGet("/", async (HttpContext context, UserStore store) =>
        {
            var userId = CurrentUserId(context);
            var index = await store.ReadIndexAsync(userId);
            return Results.Ok(new { index.Revision, index.Nodes });
        });

        nodes.MapPost("/", async (CreateNodeRequest request, HttpContext context, UserStore store) =>
        {
            var userId = CurrentUserId(context);
            var title = request.Title?.Trim() ?? "";
            if (title.Length is < 1 or > 100)
                return Results.BadRequest(new { message = "标题长度需为 1-100 个字符" });
            if (request.Type != NodeTypes.Folder && request.Type != NodeTypes.Document)
                return Results.BadRequest(new { message = "节点类型必须为 Folder 或 Document" });

            var gate = store.UserGate(userId);
            await gate.WaitAsync();
            try
            {
                store.EnsureUserDirectories(userId);
                var index = await store.ReadIndexAsync(userId);
                if (request.ExpectedRevision.HasValue && request.ExpectedRevision.Value != index.Revision)
                    return Conflict(index.Revision);

                if (request.ParentId is not null)
                {
                    var parent = index.Nodes.FirstOrDefault(n => n.NodeId == request.ParentId);
                    if (parent is null) return Results.NotFound(new { message = "父节点不存在" });
                    if (parent.Type != NodeTypes.Folder)
                        return Results.BadRequest(new { message = "文档不能作为父节点" });
                }

                var now = DateTimeOffset.UtcNow;
                var node = new DocNode
                {
                    NodeId = Guid.NewGuid().ToString("N"),
                    ParentId = request.ParentId,
                    Type = request.Type,
                    Title = title,
                    SortOrder = NextSortOrder(index, request.ParentId),
                    CreatedAt = now,
                    UpdatedAt = now,
                    DocVersion = request.Type == NodeTypes.Document ? 1 : null
                };

                if (request.Type == NodeTypes.Document)
                {
                    await store.WriteDocAsync(userId, node.NodeId, "");
                    try
                    {
                        index.Nodes.Add(node);
                        index.Revision++;
                        await store.WriteIndexAsync(userId, index);
                    }
                    catch
                    {
                        TryDeleteDoc(store, userId, node.NodeId);
                        throw;
                    }
                }
                else
                {
                    index.Nodes.Add(node);
                    index.Revision++;
                    await store.WriteIndexAsync(userId, index);
                }
                return Results.Ok(new { node, revision = index.Revision });
            }
            finally { gate.Release(); }
        });

        nodes.MapPatch("/{nodeId}", async (string nodeId, PatchNodeRequest request, HttpContext context, UserStore store) =>
        {
            var userId = CurrentUserId(context);
            if (!Validation.IsId(nodeId)) return Results.BadRequest(new { message = "节点 ID 格式错误" });
            if (request.Title is { Length: < 1 or > 100 })
                return Results.BadRequest(new { message = "标题长度需为 1-100 个字符" });

            var gate = store.UserGate(userId);
            await gate.WaitAsync();
            try
            {
                var index = await store.ReadIndexAsync(userId);
                if (request.ExpectedRevision.HasValue && request.ExpectedRevision.Value != index.Revision)
                    return Conflict(index.Revision);

                var node = index.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
                if (node is null) return Results.NotFound();

                string? newParent = node.ParentId;
                var moving = request.MoveToRoot || request.TargetParentId is not null;
                if (moving)
                {
                    newParent = request.MoveToRoot ? null : request.TargetParentId;
                    if (newParent is not null)
                    {
                        var parent = index.Nodes.FirstOrDefault(n => n.NodeId == newParent);
                        if (parent is null) return Results.NotFound(new { message = "目标父节点不存在" });
                        if (parent.Type != NodeTypes.Folder)
                            return Results.BadRequest(new { message = "文档不能作为父节点" });
                        if (WouldCreateCycle(index, nodeId, newParent))
                            return Results.BadRequest(new { message = "不能将节点移动到自身或子孙节点下" });
                    }
                }

                if (request.Title is not null) node.Title = request.Title.Trim();
                node.ParentId = newParent;
                node.UpdatedAt = DateTimeOffset.UtcNow;
                if (moving) node.SortOrder = NextSortOrder(index, newParent, nodeId);
                index.Revision++;
                await store.WriteIndexAsync(userId, index);
                return Results.Ok(new { node, revision = index.Revision });
            }
            finally { gate.Release(); }
        });

        nodes.MapDelete("/{nodeId}", async (string nodeId, bool recursive, HttpContext context, UserStore store) =>
        {
            var userId = CurrentUserId(context);
            if (!Validation.IsId(nodeId)) return Results.BadRequest(new { message = "节点 ID 格式错误" });

            var gate = store.UserGate(userId);
            await gate.WaitAsync();
            try
            {
                var index = await store.ReadIndexAsync(userId);
                var node = index.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
                if (node is null) return Results.NotFound();

                var affected = CollectSubtree(index, nodeId);
                if (affected.Count > 1 && !recursive)
                    return Results.Json(new { message = "目录非空，请使用递归删除" }, statusCode: StatusCodes.Status409Conflict);

                var ids = affected.Select(n => n.NodeId).ToHashSet();
                index.Nodes.RemoveAll(n => ids.Contains(n.NodeId));
                index.Revision++;
                await store.WriteIndexAsync(userId, index);

                foreach (var id in ids.Where(n => affected.First(x => x.NodeId == n).Type == NodeTypes.Document))
                    TryDeleteDoc(store, userId, id);

                return Results.Ok(new { deleted = ids.Count, revision = index.Revision });
            }
            finally { gate.Release(); }
        });

        return tree;
    }

    public static string CurrentUserId(HttpContext context)
        => context.User.FindFirst("sub")?.Value ?? throw new InvalidOperationException("未认证请求");

    private static long NextSortOrder(IndexFile index, string? parentId, string? excludeId = null)
        => (index.Nodes.Where(n => n.ParentId == parentId && n.NodeId != excludeId).Select(n => n.SortOrder).DefaultIfEmpty(0).Max()) + 100;

    private static bool WouldCreateCycle(IndexFile index, string nodeId, string candidateParentId)
    {
        var current = candidateParentId;
        var seen = new HashSet<string>();
        while (current is not null && seen.Add(current))
        {
            if (current == nodeId) return true;
            current = index.Nodes.FirstOrDefault(n => n.NodeId == current)?.ParentId;
        }
        return false;
    }

    private static List<DocNode> CollectSubtree(IndexFile index, string rootId)
    {
        var result = new List<DocNode>();
        var queue = new Queue<string>();
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            var node = index.Nodes.FirstOrDefault(n => n.NodeId == id);
            if (node is null) continue;
            result.Add(node);
            foreach (var child in index.Nodes.Where(n => n.ParentId == id)) queue.Enqueue(child.NodeId);
        }
        return result;
    }

    private static IResult Conflict(long revision)
        => Results.Json(new { message = "索引版本冲突，请刷新后重试", revision }, statusCode: StatusCodes.Status409Conflict);

    private static void TryDeleteDoc(UserStore store, string userId, string nodeId)
    {
        try { File.Delete(store.DocPath(userId, nodeId)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { /* 后台清理任务会回收 */ }
    }
}
