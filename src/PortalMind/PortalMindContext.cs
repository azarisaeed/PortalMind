using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;

namespace PortalMind;

public sealed record PortalMindBrand(
    string AssistantName,
    string Accent = "#5947CE",
    string Language = "en",
    string? LogoUrl = null,
    IReadOnlyList<string>? SuggestedQuestions = null);

public sealed record PortalMindContext(string Scope, PortalMindBrand Brand, object? Data = null);

public sealed record PortalMindMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

public interface IPortalMindContextProvider
{
    ValueTask<PortalMindContext?> ResolveAsync(HttpContext request, string? pageKey, CancellationToken cancellationToken);
}

public interface IPortalMindResponder
{
    Task<string> ReplyAsync(
        PortalMindContext context,
        IReadOnlyList<PortalMindMessage> messages,
        CancellationToken cancellationToken);
}
