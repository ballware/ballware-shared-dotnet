namespace Ballware.Shared.Web.Session;

/// <summary>
/// Access- und optional Refresh-Token, die zu einer Browser-Session gehören
/// (z. B. nach einem RFC-8693-Token-Exchange beim Signon).
/// </summary>
public record SessionTokens(string AccessToken, string? RefreshToken);