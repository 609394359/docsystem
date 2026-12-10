using DocSystem.Models;

namespace DocSystem.Services;

/// <summary>用户索引与文档读写。所有操作持有该用户的独立锁，不同用户互不阻塞。</summary>
public sealed class UserStore
{
    private readonly AtomicFileStorage _storage;
    private readonly AppPaths _paths;

    public UserStore(AtomicFileStorage storage, AppPaths paths)
    {
        _storage = storage;
        _paths = paths;
    }

    public SemaphoreSlim UserGate(string userId) => _storage.UserLock(userId);
    public string DocPath(string userId, string nodeId) => _paths.DocFile(userId, nodeId);

    public async Task<IndexFile> ReadIndexAsync(string userId)
        => await _storage.ReadJsonAsync<IndexFile>(_paths.IndexFile(userId)) ?? new IndexFile();

    public Task WriteIndexAsync(string userId, IndexFile index)
        => _storage.WriteJsonAsync(_paths.IndexFile(userId), index);

    public Task WriteDocAsync(string userId, string nodeId, string content)
        => _storage.WriteTextAsync(_paths.DocFile(userId, nodeId), content);

    public async Task<string?> ReadDocAsync(string userId, string nodeId)
    {
        var path = _paths.DocFile(userId, nodeId);
        return File.Exists(path) ? await File.ReadAllTextAsync(path) : null;
    }

    public void EnsureUserDirectories(string userId)
    {
        Directory.CreateDirectory(_paths.DocsDir(userId));
        Directory.CreateDirectory(_paths.AssetsDir(userId));
    }
}
