namespace PortalMind.Demo.Workspaces;

public sealed class DemoContextProvider(BusinessCatalog businesses) : IPortalMindContextProvider
{
    public ValueTask<PortalMindContext?> ResolveAsync(
        HttpContext request, string? pageKey, CancellationToken cancellationToken)
    {
        var business = businesses.Find(request.Request.RouteValues["businessId"] as string);
        if (business is null || pageKey is not (null or "overview" or "orders"))
        {
            return ValueTask.FromResult<PortalMindContext?>(null);
        }

        var prompts = pageKey == "orders"
            ? new[] { business.Copy("Latest order", "آخرین سفارش"), business.Copy("Pending orders", "سفارش‌های در انتظار پرداخت") }
            : new[]
            {
                business.Copy("Summarize orders", "خلاصهٔ سفارش‌ها"),
                business.Copy("How much are paid sales?", "فروش پرداخت‌شده چقدر است؟"),
                business.Copy("Pending orders", "سفارش‌های در انتظار پرداخت")
            };

        var brand = new PortalMindBrand(business.AssistantName, business.Accent, business.Language, business.LogoUrl, prompts);
        var pending = business.Orders.Where(order => order.Status == OrderStatus.Pending).ToArray();
        var data = new
        {
            business.Name,
            business.Currency,
            Page = pageKey ?? "overview",
            TotalOrders = business.Orders.Count,
            PaidSales = business.Orders.Where(order => order.Status == OrderStatus.Paid).Sum(order => order.Amount),
            PendingOrders = pending.Length,
            PendingAmount = pending.Sum(order => order.Amount),
            RecentOrders = business.Orders.OrderByDescending(order => order.Date).Take(10)
                .Select(order => new { order.Id, order.Date, order.Amount, Status = order.Status.ToString() }).ToArray()
        };

        return ValueTask.FromResult<PortalMindContext?>(new PortalMindContext(business.Id, brand, data));
    }
}
