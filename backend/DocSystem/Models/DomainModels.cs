using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocSystem.Models;

public static class JsonOpts
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
}

public sealed class AccountsFile
{
    public int Version { get; set; } = 1;
    public bool Initialized { get; set; }
    public List<Account> Users { get; set; } = [];
}

public sealed class Account
{
    public string UserId { get; set; } = "";
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "User";
    public string Status { get; set; } = "Active";
    public long TokenVersion { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginAt { get; set; }

    [JsonIgnore]
    public bool IsAdmin => Role == Roles.Admin;
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string User = "User";
}

public static class AccountStatus
{
    public const string Active = "Active";
    public const string Disabled = "Disabled";
}

public static class NodeTypes
{
    public const string Folder = "Folder";
    public const string Document = "Document";
}

public sealed class IndexFile
{
    public long Revision { get; set; }
    public List<DocNode> Nodes { get; set; } = [];
}

public sealed class DocNode
{
    public string NodeId { get; set; } = "";
    public string? ParentId { get; set; }
    public string Type { get; set; } = NodeTypes.Folder;
    public string Title { get; set; } = "";
    public long SortOrder { get; set; } = 100;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public long? DocVersion { get; set; }
}

public sealed class AuthUser
{
    public string UserId { get; set; } = "";
    public string Username { get; set; } = "";
    public string Role { get; set; } = "";
}
