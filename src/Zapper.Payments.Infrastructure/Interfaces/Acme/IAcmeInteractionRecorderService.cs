using Zapper.Payments.Domain.Entities;

namespace Zapper.Payments.Infrastructure.Interfaces.Acme;

public interface IAcmeInteractionRecorderService
{
    Task RecordAsync(AcmeInteraction interaction);
}
