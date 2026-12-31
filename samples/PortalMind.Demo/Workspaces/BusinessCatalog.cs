using System.Text.RegularExpressions;

namespace PortalMind.Demo.Workspaces;

public sealed class BusinessCatalog
{
    private readonly Dictionary<string, Business> byId = new(StringComparer.OrdinalIgnoreCase);

    public BusinessCatalog(IConfiguration configuration)
    {
        var profiles = configuration.GetSection("Businesses").Get<Business[]>() ?? [];
        foreach (var profile in profiles)
        {
            if (!Regex.IsMatch(profile.Id, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z") || profile.Id.Length > 60
                || string.IsNullOrWhiteSpace(profile.Name) || string.IsNullOrWhiteSpace(profile.Initials)
                || string.IsNullOrWhiteSpace(profile.AssistantName) || string.IsNullOrWhiteSpace(profile.Currency)
                || !Regex.IsMatch(profile.Accent, @"\A#[0-9a-fA-F]{6}\z") || profile.Language is not ("en" or "fa")
                || (profile.LogoFile is not null && !Regex.IsMatch(profile.LogoFile,
                    @"\A[a-zA-Z0-9_-]+\.(png|webp|avif|jpe?g)\z", RegexOptions.IgnoreCase)))
            {
                throw new InvalidOperationException($"Invalid brand settings for business '{profile.Id}'. See README.md.");
            }

            if (profile.Orders.Any(order => string.IsNullOrWhiteSpace(order.Id)
                    || string.IsNullOrWhiteSpace(order.Customer) || order.Date < new DateOnly(1900, 1, 1)
                    || order.Amount < 0 || !Enum.IsDefined(order.Status))
                || profile.Orders.Select(order => order.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != profile.Orders.Count)
            {
                throw new InvalidOperationException($"Invalid or duplicate sample orders for business '{profile.Id}'.");
            }

            if (!byId.TryAdd(profile.Id, profile))
            {
                throw new InvalidOperationException($"Duplicate business id '{profile.Id}'.");
            }
        }

        All = Array.AsReadOnly(profiles);
        Default = Find(configuration["DefaultBusiness"]) ?? throw new InvalidOperationException(
            "DefaultBusiness must match the id of a configured business.");
    }

    public IReadOnlyList<Business> All { get; }
    public Business Default { get; }

    public Business? Find(string? id) => id is null ? null : byId.GetValueOrDefault(id);

    public Business ForPath(string relativePath)
    {
        var segments = relativePath.Split('?', '#')[0].Split('/');
        return segments.Length >= 2 && segments[0].Equals("b", StringComparison.OrdinalIgnoreCase)
            ? Find(segments[1]) ?? Default
            : Default;
    }
}
