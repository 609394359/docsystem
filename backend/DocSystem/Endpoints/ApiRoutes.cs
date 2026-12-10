namespace DocSystem.Endpoints;

public static class ApiRoutes
{
    public static readonly string[] PublicPaths =
    [
        "/api/system/status",
        "/api/system/init",
        "/api/auth/login",
        "/api/crypto/public-key",
        "/api/crypto/session"
    ];
}

public static class AuthCookies
{
    public const string Token = "doc_auth";
    public const string Csrf = "doc_csrf";
}
