using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mystats.Core.Config;

namespace Mystats.Mcp.Hosting;

/// <summary>Checks a presented bearer token against the configured SHA-256, in constant time. Never stores the token.</summary>
public sealed class BearerTokenCheck
{
    private const string Scheme = "Bearer ";
    internal const string ToolClaim = "mystats:tool";
    private readonly McpServerConfig.Client[] _clients;

    /// <summary>Creates the check.</summary>
    public BearerTokenCheck(McpServerConfig config)
    {
        _clients = [new(config.TokenHash, config.Tools), .. config.AdditionalClients];
    }

    /// <summary>Whether the <c>Authorization</c> header carries the right token.</summary>
    public bool IsAuthorized(string? authorizationHeader) => Authenticate(authorizationHeader) is not null;

    internal ClaimsPrincipal? Authenticate(string? authorizationHeader)
    {
        if (authorizationHeader is null || !authorizationHeader.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string token = authorizationHeader[Scheme.Length..].Trim();
        if (token.Length == 0)
        {
            return null;
        }

        byte[] presented = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        McpServerConfig.Client? match = null;
        foreach (var client in _clients)
        {
            if (CryptographicOperations.FixedTimeEquals(presented, client.Hash))
            {
                match = client;
            }
        }

        return match is null ? null : new ClaimsPrincipal(new ClaimsIdentity(
            match.Tools.Select(tool => new Claim(ToolClaim, tool)), "Bearer"));
    }
}

/// <summary>Rejects every request without the right bearer token, except the liveness endpoint.</summary>
public sealed class BearerAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly BearerTokenCheck _check;

    /// <summary>Creates the middleware.</summary>
    public BearerAuthMiddleware(RequestDelegate next, BearerTokenCheck check)
    {
        _next = next;
        _check = check;
    }

    /// <summary>Runs the check.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.Equals(McpApp.HealthPath, StringComparison.OrdinalIgnoreCase))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (_check.Authenticate(context.Request.Headers.Authorization.ToString()) is not { } user)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer";
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("{}").ConfigureAwait(false);
            return;
        }

        context.User = user;
        context.Response.Headers.CacheControl = "private, no-store";
        await _next(context).ConfigureAwait(false);
    }
}
