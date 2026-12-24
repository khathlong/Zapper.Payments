using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zapper.Payments.Domain.Entities;
using Zapper.Payments.Infrastructure.Interfaces.Acme;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;

namespace Zapper.Payments.Infrastructure.Services.Acme;

/// <summary>
/// Writes each call in its own context and transaction, so the audit survives a failed business transaction.
/// A failure here never changes the call's outcome.
/// </summary>
public sealed partial class AcmeInteractionRecorderService(IServiceScopeFactory scopeFactory, ILogger<AcmeInteractionRecorderService> logger) : IAcmeInteractionRecorderService
{
    private const int MaxNonJsonLength = 4096;

    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);

    public async Task RecordAsync(AcmeInteraction interaction)
    {
        ArgumentNullException.ThrowIfNull(interaction);

        interaction.ResponseBody = AsJson(interaction.ResponseBody);
        try
        {
            // Not the caller's token: a cancelled call may still have reached Acme and must be on record.
            using var timeout = new CancellationTokenSource(WriteTimeout);
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
            db.AcmeInteractions.Add(interaction);
            await db.SaveChangesAsync(timeout.Token);
        }
        catch (Exception exception)
        {
            Telemetry.AcmeAuditFailures.Add(1);
            LogAuditFailed(logger, exception, interaction.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not record Acme interaction {InteractionId}")]
    private static partial void LogAuditFailed(ILogger logger, Exception exception, Guid interactionId);

    /// <summary>The body as received, or as a truncated JSON string when it is not JSON.</summary>
    private static string? AsJson(string? body)
    {
        if (string.IsNullOrEmpty(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return body;
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(body.Length > MaxNonJsonLength ? body[..MaxNonJsonLength] : body);
        }
    }
}
