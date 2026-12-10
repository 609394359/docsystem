using DocSystem.Models;
using Microsoft.Extensions.Caching.Memory;

namespace DocSystem.Services;

/// <summary>账号索引：文件内容快照缓存 1 秒，状态变更后主动驱逐，保证会话 1 秒内吊销。</summary>
public sealed class AccountStore
{
    private const string CacheKey = "accounts-state";
    private readonly IMemoryCache _cache;
    private readonly AtomicFileStorage _storage;
    private readonly AppPaths _paths;

    public AccountStore(IMemoryCache cache, AtomicFileStorage storage, AppPaths paths)
    {
        _cache = cache;
        _storage = storage;
        _paths = paths;
    }

    public sealed record State(bool Initialized, List<Account> Users);

    public async Task<State> GetStateAsync()
    {
        if (_cache.TryGetValue(CacheKey, out State? cached) && cached is not null) return cached;

        await _storage.AccountLock.WaitAsync();
        try
        {
            if (_cache.TryGetValue(CacheKey, out cached) && cached is not null) return cached;
            var state = await LoadAsync();
            _cache.Set(CacheKey, state, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(1)
            });
            return state;
        }
        finally { _storage.AccountLock.Release(); }
    }

    public async Task<bool> IsInitializedAsync() => (await GetStateAsync()).Initialized;

    public async Task<Account?> GetByIdAsync(string userId)
        => (await GetStateAsync()).Users.FirstOrDefault(u => u.UserId == userId);

    public async Task<Account?> GetByUsernameAsync(string username)
        => (await GetStateAsync()).Users.FirstOrDefault(u =>
            string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));

    public void Invalidate() => _cache.Remove(CacheKey);

    /// <summary>在账号全局锁内读取最新文件并修改，写盘成功后驱逐缓存。</summary>
    public async Task MutateAsync(Func<AccountsFile, Task> mutate)
    {
        await _storage.AccountLock.WaitAsync();
        try
        {
            var file = await _storage.ReadJsonAsync<AccountsFile>(_paths.AccountsFile) ?? new AccountsFile();
            await mutate(file);
            await _storage.WriteJsonAsync(_paths.AccountsFile, file);
            Invalidate();
        }
        finally { _storage.AccountLock.Release(); }
    }

    /// <summary>初始化双重检查：锁内再次确认未初始化，确保只产生一个 Admin。</summary>
    public async Task<bool> InitializeAdminAsync(string username, string passwordHash)
    {
        await _storage.AccountLock.WaitAsync();
        try
        {
            var file = await _storage.ReadJsonAsync<AccountsFile>(_paths.AccountsFile) ?? new AccountsFile();
            if (file.Initialized || file.Users.Any(u => u.IsAdmin)) return false;

            file.Version = 1;
            file.Initialized = true;
            file.Users.Add(new Account
            {
                UserId = Guid.NewGuid().ToString("N"),
                Username = username,
                PasswordHash = passwordHash,
                Role = Roles.Admin,
                Status = AccountStatus.Active,
                TokenVersion = 1,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _storage.WriteJsonAsync(_paths.AccountsFile, file);
            Invalidate();
            return true;
        }
        finally { _storage.AccountLock.Release(); }
    }

    private async Task<State> LoadAsync()
    {
        var file = await _storage.ReadJsonAsync<AccountsFile>(_paths.AccountsFile);
        return new State(file?.Initialized ?? false, file?.Users ?? []);
    }
}
