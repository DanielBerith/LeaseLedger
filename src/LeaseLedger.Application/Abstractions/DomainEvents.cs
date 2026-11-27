using LeaseLedger.Domain.Common;

namespace LeaseLedger.Application.Abstractions;

/// <summary>
/// Implement this and register it in DI to react to a domain event (for example, to send a
/// notification when a lease goes into arrears). Handlers run after the change has been saved.
/// </summary>
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken);
}
