namespace Zapper.Payments.Domain.Entities;

public sealed class SubMerchant
{
    public string Id { get; set; } = string.Empty;
    public string TradingName { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string MerchantCategoryCode { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
