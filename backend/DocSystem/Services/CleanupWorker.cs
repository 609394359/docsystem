using System.Text.RegularExpressions;
using DocSystem.Models;

namespace DocSystem.Services;

/// <summary>每 24 小时回收孤儿 .md（超过 24 小时）与无引用图片（超过 7 天）。</summary>
public sealed class CleanupWorker(
    AppPaths paths,
    AtomicFileStorage storage,
    ILogger<CleanupWorker> logger) : BackgroundService
{
    private static readonly Regex UserDirPattern = new("^[a-f0-9]{32}$", RegexOptions.Compiled);
    private static readonly Regex AssetRefPattern = new(
        @"/api/assets/([a-f0-9]{32}\.(?:jpg|png|gif|webp))", RegexOptions.Compiled);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try { await CleanupAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "孤儿资源清理失败"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CleanupAsync(CancellationToken ct)
    {
        if (!Directory.Exists(paths.UsersRoot)) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var dir in Directory.EnumerateDirectories(paths.UsersRoot))
        {
            ct.ThrowIfCancellationRequested();
            var userId = Path.GetFileName(dir);
            if (!UserDirPattern.IsMatch(userId)) continue;
            var index = await storage.ReadJsonAsync<IndexFile>(paths.IndexFile(userId), ct) ?? new IndexFile();
            var validDocs = index.Nodes.Where(n => n.Type == NodeTypes.Document)
                .Select(n => n.NodeId).ToHashSet(StringComparer.Ordinal);

            var docsDir = paths.DocsDir(userId);
            if (Directory.Exists(docsDir))
            {
                foreach (var file in Directory.EnumerateFiles(docsDir, "*.md"))
                {
                    var nodeId = Path.GetFileNameWithoutExtension(file);
                    if (validDocs.Contains(nodeId)) continue;
                    if (now - File.GetLastWriteTimeUtc(file) < TimeSpan.FromHours(24)) continue;
                    TryDelete(file, "孤儿文档");
                }
            }

            var referenced = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in index.Nodes.Where(n => n.Type == NodeTypes.Document))
            {
                var docPath = paths.DocFile(userId, node.NodeId);
                if (!File.Exists(docPath)) continue;
                var text = await File.ReadAllTextAsync(docPath, ct);
                foreach (Match match in AssetRefPattern.Matches(text)) referenced.Add(match.Groups[1].Value);
            }

            var assetsDir = paths.AssetsDir(userId);
            if (Directory.Exists(assetsDir))
            {
                foreach (var file in Directory.EnumerateFiles(assetsDir))
                {
                    if (referenced.Contains(Path.GetFileName(file))) continue;
                    if (now - File.GetLastWriteTimeUtc(file) < TimeSpan.FromDays(7)) continue;
                    TryDelete(file, "孤儿图片");
                }
            }
        }
    }

    private void TryDelete(string file, string kind)
    {
        try { File.Delete(file); logger.LogInformation("清理{kind}：{file}", kind, file); }
        catch (IOException ex) { logger.LogWarning(ex, "清理{kind}失败：{file}", kind, file); }
        catch (UnauthorizedAccessException ex) { logger.LogWarning(ex, "清理{kind}失败：{file}", kind, file); }
    }
}
