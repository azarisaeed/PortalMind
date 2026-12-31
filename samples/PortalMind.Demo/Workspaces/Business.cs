using System.Globalization;

namespace PortalMind.Demo.Workspaces;

public sealed class Business
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Initials { get; init; } = "";
    public string? LogoFile { get; init; }
    public string Accent { get; init; } = "#5646C6";
    public string AssistantName { get; init; } = "";
    public string Language { get; init; } = "en";
    public string Currency { get; init; } = "USD";
    public IReadOnlyList<Order> Orders { get; init; } = [];

    public bool IsPersian => Language == "fa";
    public string Direction => IsPersian ? "rtl" : "ltr";
    public string Path => $"/b/{Id}";
    public string? LogoUrl => LogoFile is null ? null : $"/logos/{LogoFile}";

    public string Copy(string english, string persian) => IsPersian ? persian : english;

    public string AccentInk
    {
        get
        {
            var rgb = int.Parse(Accent.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var luminance = .2126 * LinearChannel(rgb >> 16)
                + .7152 * LinearChannel((rgb >> 8) & 255)
                + .0722 * LinearChannel(rgb & 255);
            return luminance > .179 ? "#000000" : "#ffffff";
        }
    }

    public string Number(decimal number) => LocalDigits(number.ToString("#,0.##", CultureInfo.InvariantCulture));

    public string Money(decimal amount) => $"{Number(amount)} {Currency}";

    public string Date(DateOnly date) => LocalDigits(date.ToString("d",
        CultureInfo.GetCultureInfo(IsPersian ? "fa-IR" : "en-US")));

    public string Status(OrderStatus status) => status switch
    {
        OrderStatus.Paid => Copy("Paid", "پرداخت‌شده"),
        OrderStatus.Pending => Copy("Pending", "در انتظار پرداخت"),
        OrderStatus.Cancelled => Copy("Cancelled", "لغوشده"),
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    private string LocalDigits(string value) => IsPersian
        ? string.Concat(value.Select(character => char.IsAsciiDigit(character) ? (char)('۰' + character - '0') : character))
        : value;

    private static double LinearChannel(int channel)
    {
        var value = channel / 255d;
        return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
    }
}

public sealed record Order
{
    public string Id { get; init; } = "";
    public string Customer { get; init; } = "";
    public DateOnly Date { get; init; }
    public decimal Amount { get; init; }
    public OrderStatus Status { get; init; }
}

public enum OrderStatus
{
    Paid,
    Pending,
    Cancelled
}
