namespace PortalMind.Demo.Workspaces;

public sealed class DemoResponder(BusinessCatalog businesses) : IPortalMindResponder
{
    public Task<string> ReplyAsync(
        PortalMindContext context, IReadOnlyList<PortalMindMessage> messages, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var business = businesses.Find(context.Scope) ?? throw new InvalidOperationException("Unknown demo workspace.");
        return Task.FromResult(ReplyLocally(business, messages[^1].Content));
    }

    private static string ReplyLocally(Business business, string question)
    {
        var normalized = question.ToLowerInvariant().Replace('ي', 'ی').Replace('ك', 'ک').Replace('\u200c', ' ');
        var orders = business.Orders;
        var pending = orders.Where(order => order.Status == OrderStatus.Pending).ToArray();
        var revenue = orders.Where(order => order.Status == OrderStatus.Paid).Sum(order => order.Amount);

        if (normalized.Contains("pending") || normalized.Contains("انتظار"))
        {
            return business.Copy(
                $"Orders awaiting payment: {business.Number(pending.Length)}. Total: {business.Money(pending.Sum(order => order.Amount))}.",
                $"{business.Number(pending.Length)} سفارش به مبلغ {business.Money(pending.Sum(order => order.Amount))} در انتظار پرداخت است.");
        }

        if (normalized.Contains("recent") || normalized.Contains("latest") || normalized.Contains("آخرین") || normalized.Contains("اخیر"))
        {
            var latest = orders.OrderByDescending(order => order.Date).FirstOrDefault();
            return latest is null
                ? business.Copy("There are no orders yet.", "هنوز سفارشی ثبت نشده است.")
                : business.Copy(
                    $"The latest order is {latest.Id}, dated {business.Date(latest.Date)}. Its total is {business.Money(latest.Amount)} and its status is {business.Status(latest.Status)}.",
                    $"آخرین سفارش {latest.Id} در تاریخ {business.Date(latest.Date)} ثبت شده است. مبلغ آن {business.Money(latest.Amount)} و وضعیت آن «{business.Status(latest.Status)}» است.");
        }

        if (normalized.Contains("sales") || normalized.Contains("revenue") || normalized.Contains("فروش") || normalized.Contains("درآمد"))
        {
            return business.Copy(
                $"Paid sales total {business.Money(revenue)} across {business.Number(orders.Count(order => order.Status == OrderStatus.Paid))} paid orders.",
                $"فروش پرداخت‌شده {business.Money(revenue)} است و از {business.Number(orders.Count(order => order.Status == OrderStatus.Paid))} سفارش به دست آمده است.");
        }

        if (normalized.Contains("summary") || normalized.Contains("order") || normalized.Contains("overview")
            || normalized.Contains("خلاصه") || normalized.Contains("سفارش"))
        {
            return business.Copy(
                $"{business.Name} has {business.Number(orders.Count)} orders. {business.Number(pending.Length)} await payment and paid sales total {business.Money(revenue)}.",
                $"{business.Name} {business.Number(orders.Count)} سفارش دارد. {business.Number(pending.Length)} سفارش در انتظار پرداخت است و فروش پرداخت‌شده {business.Money(revenue)} است.");
        }

        return business.Copy(
            "The local demo can summarize the orders, report paid sales, count pending orders, or find the latest order. Try one of the suggested questions.",
            "دموی محلی می‌تواند سفارش‌ها را خلاصه کند، فروش پرداخت‌شده و سفارش‌های در انتظار پرداخت را گزارش دهد یا آخرین سفارش را پیدا کند. یکی از سؤال‌های پیشنهادی را امتحان کنید.");
    }
}
