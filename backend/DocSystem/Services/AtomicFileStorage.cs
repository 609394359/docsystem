using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using DocSystem.Models;

namespace DocSystem.Services;

/// <summary>
/// 统一原子落盘：账号全局锁、用户按 ID 隔离锁，写入先落临时文件并 FlushToDisk，再原子替换。
/// </summary>
public sealed class AtomicFileStorage
{
    private readonly SemaphoreSlim _accountLock = new(1, 1);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _userLocks = new();

    public SemaphoreSlim AccountLock => _accountLock;
    public SemaphoreSlim UserLock(string userId) => _userLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));

    public async Task<T?> ReadJsonAsync<T>(string path, CancellationToken ct = default) where T : class
    {
        if (!File.Exists(path)) return null;
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        return await JsonSerializer.DeserializeAsync<T>(fs, JsonOpts.Options, ct);
    }

    public async Task WriteJsonAsync<T>(string path, T value, CancellationToken ct = default)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, JsonOpts.Options);
        await WriteBytesAsync(path, bytes, ct);
    }

    public async Task WriteTextAsync(string path, string content, CancellationToken ct = default)
        => await WriteBytesAsync(path, Encoding.UTF8.GetBytes(content), ct);

    public async Task WriteBytesAsync(string path, byte[] bytes, CancellationToken ct = default)
        => await WriteBytesCoreAsync(path, bytes, ct);

    private async Task WriteBytesCoreAsync(string path, byte[] bytes, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await fs.WriteAsync(bytes, ct);
                await fs.FlushAsync(ct);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp))
            {
                try { File.Delete(tmp); } catch (IOException) { /* 后台清理任务可回收 */ }
            }
        }
    }
}
