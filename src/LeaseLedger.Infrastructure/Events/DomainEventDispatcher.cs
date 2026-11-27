using System.Collections.Concurrent;
using System.Reflection;
using LeaseLedger.Application.Abstractions;
using LeaseLedger.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LeaseLedger.Infrastructure.Events;

/// <summary>
/// Dispatches events in-process, after the save has committed, to every registered
/// <see cref="IDomainEventHandler{TEvent}"/>. A failing handler is logged and does not undo the save
/// or stop other handlers. Delivery is at most once; move to an outbox when notifications must not be lost.
/// </summary>
internal sealed class DomainEventDispatcher(IServiceProvider services, ILogger<DomainEventDispatcher> logger)
    : IDomainEventDispatcher
{
    private static readonly MethodInfo DispatchToHandlersMethod =
        typeof(DomainEventDispatcher).GetMethod(nameof(DispatchToHandlersAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly ConcurrentDictionary<Type, Func<IServiceProvider, IDomainEvent, ILogger, CancellationToken, Task>> Dispatchers = new();

    public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken)
    {
        foreach (var domainEvent in domainEvents)
        {
            logger.LogInformation("Domain event {EventType}: {DomainEvent}", domainEvent.GetType().Name, domainEvent);

            var dispatch = Dispatchers.GetOrAdd(
                domainEvent.GetType(),
                type => DispatchToHandlersMethod.MakeGenericMethod(type)
                    .CreateDelegate<Func<IServiceProvider, IDomainEvent, ILogger, CancellationToken, Task>>());
            await dispatch(services, domainEvent, logger, cancellationToken);
        }
    }

    private static async Task DispatchToHandlersAsync<TEvent>(
        IServiceProvider services,
        IDomainEvent domainEvent,
        ILogger logger,
        CancellationToken cancellationToken)
        where TEvent : IDomainEvent
    {
        foreach (var handler in services.GetServices<IDomainEventHandler<TEvent>>())
        {
            try
            {
                await handler.HandleAsync((TEvent)domainEvent, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Handler {Handler} failed for {EventType}", handler.GetType().Name, typeof(TEvent).Name);
            }
        }
    }
}

internal sealed class NullDomainEventDispatcher : IDomainEventDispatcher
{
    public static readonly NullDomainEventDispatcher Instance = new();

    public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken) => Task.CompletedTask;
}
