namespace Zapper.Payments.Domain.Entities;

public sealed class StoredCard
{
    public Guid Id { get; set; }
    public string CustomerId { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
