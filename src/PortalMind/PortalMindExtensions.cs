using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace PortalMind;

public static class PortalMindExtensions
{
    private const int MaxMessages = 19;
    private const int MaxQuestionLength = 600;
    private const int MaxReplyLength = 2400;
    private const int MaxPageKeyLength = 120;
    private const string ScopePurpose = "PortalMind.ChatScope.v1";
    private const string OpenAiClient = "PortalMind.OpenAi";

    public static IServiceCollection AddPortalMind<TContext, TResponder>(this IServiceCollection services)
        where TContext : class, IPortalMindContextProvider
        where TResponder : class, IPortalMindResponder
    {
        AddInfrastructure(services);
        services.AddScoped<IPortalMindContextProvider, TContext>();
        services.AddScoped<IPortalMindResponder, TResponder>();
        return services;
    }

    public static IServiceCollection AddPortalMindProfile<TContext, TResponder>(
        this IServiceCollection services, string profile)
        where TContext : class, IPortalMindContextProvider
        where TResponder : class, IPortalMindResponder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profile);
        AddInfrastructure(services);
        services.AddKeyedScoped<IPortalMindContextProvider, TContext>(profile);
        services.AddKeyedScoped<IPortalMindResponder, TResponder>(profile);
        return services;
    }

    public static IServiceCollection AddPortalMindOpenAi<TContext>(
        this IServiceCollection services, Uri endpoint, string model, string? apiKey = null, string? profile = null)
        where TContext : class, IPortalMindContextProvider
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        if (!endpoint.IsAbsoluteUri || (endpoint.Scheme != Uri.UriSchemeHttps
                && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback))
            || !string.IsNullOrEmpty(endpoint.UserInfo))
        {
            throw new ArgumentException("Use an HTTPS or loopback HTTP chat completions URL.", nameof(endpoint));
        }

        var settings = new OpenAiSettings(endpoint, model, apiKey);
        services.AddHttpClient(OpenAiClient, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.MaxResponseContentBufferSize = 256 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        AddInfrastructure(services);
        IPortalMindResponder CreateResponder(IServiceProvider provider) => new OpenAiPortalMindResponder(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(OpenAiClient), settings);

        if (profile is null)
        {
            services.AddScoped<IPortalMindContextProvider, TContext>();
            services.AddScoped(CreateResponder);
        }
        else
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(profile);
            services.AddKeyedScoped<IPortalMindContextProvider, TContext>(profile);
            services.AddKeyedScoped<IPortalMindResponder>(profile, (provider, _) => CreateResponder(provider));
        }

        return services;
    }

    public static RouteGroupBuilder MapPortalMind(this IEndpointRouteBuilder endpoints, string prefix = "/portalmind")
        => MapEndpoints(endpoints, prefix, profile: null);

    public static RouteGroupBuilder MapPortalMindProfile(
        this IEndpointRouteBuilder endpoints, string profile, string prefix = "/portalmind")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profile);
        var registrations = endpoints.ServiceProvider.GetRequiredService<IServiceProviderIsKeyedService>();
        if (!registrations.IsKeyedService(typeof(IPortalMindContextProvider), profile)
            || !registrations.IsKeyedService(typeof(IPortalMindResponder), profile))
        {
            throw new InvalidOperationException($"PortalMind profile '{profile}' has not been registered.");
        }

        return MapEndpoints(endpoints, prefix, profile);
    }

    private static void AddInfrastructure(IServiceCollection services)
    {
        services.AddAntiforgery();
        services.AddDataProtection();
    }

    private static RouteGroupBuilder MapEndpoints(IEndpointRouteBuilder endpoints, string prefix, string? profile)
    {
        var group = endpoints.MapGroup(prefix).RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            var result = await next(context);
            var headers = context.HttpContext.Response.Headers;
            if (!headers.ContainsKey("Cache-Control"))
            {
                headers.CacheControl = "no-store";
            }

            return result;
        });
        group.MapGet("/session", (HttpContext http, string? pageKey, IAntiforgery antiforgery,
            IDataProtectionProvider protection, CancellationToken cancellationToken) =>
            GetSessionAsync(http, pageKey, profile, antiforgery, protection, cancellationToken));
        group.MapPost("/chat", (HttpContext http, ChatRequest request, IAntiforgery antiforgery,
            IDataProtectionProvider protection, ILoggerFactory loggerFactory, CancellationToken cancellationToken) =>
            ChatAsync(http, request, profile, antiforgery, protection, loggerFactory, cancellationToken));
        return group;
    }

    private static async Task<IResult> GetSessionAsync(
        HttpContext http, string? pageKey, string? profile,
        IAntiforgery antiforgery, IDataProtectionProvider protection, CancellationToken cancellationToken)
    {
        if (pageKey?.Length > MaxPageKeyLength)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest);
        }

        var context = await Resolve<IPortalMindContextProvider>(http, profile).ResolveAsync(http, pageKey, cancellationToken);
        if (context is null || string.IsNullOrWhiteSpace(context.Scope))
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound);
        }

        var csrf = antiforgery.GetAndStoreTokens(http);
        var scope = ScopeProtector(protection, profile).Protect(context.Scope);
        return Results.Json(new { context.Brand, Scope = scope, csrf.HeaderName, csrf.RequestToken }, JsonSerializerOptions.Web);
    }

    private static async Task<IResult> ChatAsync(
        HttpContext http, ChatRequest request, string? profile,
        IAntiforgery antiforgery, IDataProtectionProvider protection, ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!IsValid(request))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            await antiforgery.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest);
        }

        var context = await Resolve<IPortalMindContextProvider>(http, profile).ResolveAsync(http, request.PageKey, cancellationToken);
        if (context is null || string.IsNullOrWhiteSpace(context.Scope))
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound);
        }

        try
        {
            var scope = ScopeProtector(protection, profile).Unprotect(request.Scope!);
            if (!string.Equals(scope, context.Scope, StringComparison.Ordinal))
            {
                return Results.Problem(statusCode: StatusCodes.Status409Conflict);
            }
        }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            return Results.Problem(statusCode: StatusCodes.Status409Conflict);
        }

        try
        {
            var responder = Resolve<IPortalMindResponder>(http, profile);
            var reply = (await responder.ReplyAsync(context, request.Messages!, cancellationToken))?.Trim();
            if (!string.IsNullOrEmpty(reply))
            {
                return Results.Json(new { Answer = reply.Length <= MaxReplyLength ? reply : reply[..(MaxReplyLength - 1)] + "…" },
                    JsonSerializerOptions.Web);
            }

            return Results.Problem(statusCode: StatusCodes.Status502BadGateway);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidDataException
            || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            loggerFactory.CreateLogger("PortalMind").LogWarning("The assistant responder failed with {ErrorType}.", error.GetType().Name);
            return Results.Problem(statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static T Resolve<T>(HttpContext http, string? profile) where T : notnull
        => profile is null ? http.RequestServices.GetRequiredService<T>() : http.RequestServices.GetRequiredKeyedService<T>(profile);

    private static IDataProtector ScopeProtector(IDataProtectionProvider protection, string? profile)
        => profile is null ? protection.CreateProtector(ScopePurpose) : protection.CreateProtector(ScopePurpose, profile);

    private static bool IsValid(ChatRequest request)
    {
        if (request.Scope is not { Length: > 0 and <= 4096 }
            || request.PageKey?.Length > MaxPageKeyLength
            || request.Messages is not { Count: > 0 and <= MaxMessages } messages
            || messages.Count % 2 == 0)
        {
            return false;
        }

        for (var index = 0; index < messages.Count; index++)
        {
            var userTurn = index % 2 == 0;
            var message = messages[index];
            if (message?.Role != (userTurn ? "user" : "assistant")
                || string.IsNullOrWhiteSpace(message.Content)
                || message.Content.Length > (userTurn ? MaxQuestionLength : MaxReplyLength))
            {
                return false;
            }
        }

        return true;
    }

    private sealed record ChatRequest(
        [property: JsonPropertyName("scope")] string? Scope,
        [property: JsonPropertyName("pageKey")] string? PageKey,
        [property: JsonPropertyName("messages")] List<PortalMindMessage>? Messages);
}
