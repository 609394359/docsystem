namespace DocSystem.Services;

/// <summary>物理路径集中管理。DATA_DIR 可覆盖默认数据目录，生产环境建议挂到 /data。</summary>
public sealed class AppPaths
{
    public string DataRoot { get; }
    public string AccountsFile => Path.Combine(DataRoot, "accounts.json");
    public string UsersRoot => Path.Combine(DataRoot, "users");

    public AppPaths(IConfiguration configuration)
    {
        var configured = configuration["DATA_DIR"];
        if (string.IsNullOrWhiteSpace(configured)) configured = Environment.GetEnvironmentVariable("DATA_DIR");
        DataRoot = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(AppContext.BaseDirectory, "data")
            : Path.GetFullPath(configured);
        Directory.CreateDirectory(UsersRoot);
    }

    public string UserRoot(string userId) => Path.Combine(UsersRoot, userId);
    public string IndexFile(string userId) => Path.Combine(UserRoot(userId), "index.json");
    public string DocsDir(string userId) => Path.Combine(UserRoot(userId), "docs");
    public string AssetsDir(string userId) => Path.Combine(UserRoot(userId), "assets");
    public string DocFile(string userId, string nodeId) => Path.Combine(DocsDir(userId), nodeId + ".md");
}
