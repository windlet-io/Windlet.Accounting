using Evento;

namespace Tests.Fakes;

/// <summary>
/// The repository in memory, shaped like the real one: a stream per aggregate id, and an aggregate rebuilt from its stream
/// on every load (so a test proves the Apply transitions, not an instance kept warm). Two aggregates of different kinds may
/// share a stream id, as a workspace's account and its people do.
/// </summary>
public class InMemoryDomainRepository : IDomainRepository
{
    private readonly Dictionary<string, List<Event>> _eventStore = new(StringComparer.Ordinal);

    public Dictionary<string, List<Event>> EventStore => _eventStore;

    /// <summary>The next save with this ordinal (counted from when it is set) throws, as a process dying mid-act; nothing of it is stored.</summary>
    public int? FailOnSave
    {
        get => _failOnSave;
        set { _failOnSave = value; _saves = 0; }
    }
    private int? _failOnSave;
    private int _saves;

    public IEnumerable<Event> Save<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate
    {
        var uncommittedEvents = aggregate.UncommitedEvents().ToList();
        if (uncommittedEvents.Count == 0) return uncommittedEvents;
        if (aggregate.AggregateId.Length == 0) throw new InvalidOperationException("an aggregate with no id cannot be saved");
        if (_failOnSave is { } failing && ++_saves == failing) throw new InvalidOperationException("the process went down mid-act");
        if (!_eventStore.TryGetValue(aggregate.AggregateId, out var stream))
            _eventStore[aggregate.AggregateId] = stream = [];
        stream.AddRange(uncommittedEvents);
        aggregate.ClearUncommitedEvents();
        return uncommittedEvents;
    }

    public Task<IEnumerable<Event>> SaveAsync<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate =>
        Task.FromResult(Save(aggregate));

    public TResult GetById<TResult>(string correlationId) where TResult : IAggregate, new()
    {
        if (!_eventStore.TryGetValue(correlationId, out var stream)) throw new AggregateNotFoundException("inmemory");
        var aggregate = new TResult();
        foreach (var evt in stream) aggregate.ApplyEvent(evt);
        // A stream that holds only another kind's events rebuilds nothing of this kind.
        if (aggregate.AggregateId.Length == 0) throw new AggregateNotFoundException("inmemory");
        return aggregate;
    }

    public TResult GetById<TResult>(string correlationId, int eventsToLoad) where TResult : IAggregate, new() => GetById<TResult>(correlationId);

    public void DeleteAggregate<TAggregate>(string correlationId, bool hard) => _eventStore.Remove(correlationId);
}
