namespace DocSystem.Endpoints;

public static class ApiRoutes
{
    public static readonly string[] PublicPaths =
    [
        "/api/system/status",
        "/api/system/init",
        "/api/auth/login"
    ];
}

public static class AuthCookies
{
    public const string Token = "doc_auth";
    public const string Csrf = "doc_csrf";
}
