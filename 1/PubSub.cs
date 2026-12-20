using TouristTrips.Shared;

namespace TouristTrips.Server;

public sealed class TripEvent
{
  public string EventType { get; init; } = "";
  public int EntityId { get; init; }
  public DateTime Timestamp { get; init; } = DateTime.UtcNow;
  public Dictionary<string, object?> Data { get; init; } = new();

  public void Validate()
  {
    if (string.IsNullOrWhiteSpace(EventType))
    {
      throw new ArgumentException("Тип события не указан.");
    }

    if (EventType is not ("BookingCreated" or "BookingCancelled" or "PaymentCompleted"))
    {
      throw new ArgumentException($"Неизвестный тип события: {EventType}");
    }

    if (EntityId <= 0)
    {
      throw new ArgumentException("Некорректный идентификатор объекта события.");
    }
  }
}

public sealed class SubscriberResult
{
  public string Subscriber { get; init; } = "";
  public bool Success { get; init; }
  public string Message { get; init; } = "";
  public int Attempts { get; init; }
  public TimeSpan ProcessingTime { get; init; }
}

public sealed class DeliveryResult
{
  public bool BrokerAvailable { get; init; }
  public bool Published { get; init; }
  public string BrokerName { get; init; } = "";
  public string Message { get; init; } = "";
  public List<SubscriberResult> Subscribers { get; init; } = new();
  public TimeSpan DeliveryTime { get; init; }
}

public interface ISubscriber
{
  string Name { get; }
  IReadOnlyCollection<string> Subscriptions { get; }
  bool Available { get; set; }
  Task<SubscriberResult> HandleAsync(TripEvent tripEvent, CancellationToken cancellationToken = default);
  void Subscribe(string eventType);
  void Unsubscribe(string eventType);
}

public sealed class LoggerSubscriber : ISubscriber
{
  private readonly HashSet<string> _subscriptions = new();
  public string Name => "Logger";
  public IReadOnlyCollection<string> Subscriptions => _subscriptions;
  public bool Available { get; set; } = true;

  public LoggerSubscriber(params string[] eventTypes)
  {
    foreach (string eventType in eventTypes) Subscribe(eventType);
  }

  public void Subscribe(string eventType) => _subscriptions.Add(eventType);
  public void Unsubscribe(string eventType) => _subscriptions.Remove(eventType);

  public async Task<SubscriberResult> HandleAsync(
      TripEvent tripEvent,
      CancellationToken cancellationToken = default)
  {
    DateTime start = DateTime.Now;
    if (!Available) throw new InvalidOperationException("Logger недоступен.");

    await Task.Delay(1000, cancellationToken);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Logger → SUCCESS Event={tripEvent.EventType} EntityId={tripEvent.EntityId}");
    return new SubscriberResult
    {
      Subscriber = Name,
      Success = true,
      Message = "Событие записано в журнал.",
      Attempts = 1,
      ProcessingTime = DateTime.Now - start
    };
  }
}

public sealed class BookingSubscriber : ISubscriber
{
  private readonly HashSet<string> _subscriptions = new();
  public string Name => "BookingService";
  public IReadOnlyCollection<string> Subscriptions => _subscriptions;
  public bool Available { get; set; } = true;

  public BookingSubscriber(params string[] eventTypes)
  {
    foreach (string eventType in eventTypes) Subscribe(eventType);
  }

  public void Subscribe(string eventType) => _subscriptions.Add(eventType);
  public void Unsubscribe(string eventType) => _subscriptions.Remove(eventType);

  public async Task<SubscriberResult> HandleAsync(
      TripEvent tripEvent,
      CancellationToken cancellationToken = default)
  {
    DateTime start = DateTime.Now;
    if (!Available) throw new InvalidOperationException("BookingService недоступен.");

    await Task.Delay(3000, cancellationToken);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] BookingService → SUCCESS Event={tripEvent.EventType} EntityId={tripEvent.EntityId}");
    return new SubscriberResult
    {
      Subscriber = Name,
      Success = true,
      Message = "Состояние бронирования обработано.",
      Attempts = 1,
      ProcessingTime = DateTime.Now - start
    };
  }
}

public sealed class NotificationSubscriber : ISubscriber
{
  private readonly HashSet<string> _subscriptions = new();
  public string Name => "NotificationService";
  public IReadOnlyCollection<string> Subscriptions => _subscriptions;
  public bool Available { get; set; } = true;

  public NotificationSubscriber(params string[] eventTypes)
  {
    foreach (string eventType in eventTypes) Subscribe(eventType);
  }

  public void Subscribe(string eventType) => _subscriptions.Add(eventType);
  public void Unsubscribe(string eventType) => _subscriptions.Remove(eventType);

  public async Task<SubscriberResult> HandleAsync(
      TripEvent tripEvent,
      CancellationToken cancellationToken = default)
  {
    DateTime start = DateTime.Now;
    if (!Available) throw new InvalidOperationException("NotificationService недоступен.");

    await Task.Delay(2000, cancellationToken);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] NotificationService → SUCCESS Event={tripEvent.EventType} EntityId={tripEvent.EntityId}");
    return new SubscriberResult
    {
      Subscriber = Name,
      Success = true,
      Message = "Уведомление туристу сформировано.",
      Attempts = 1,
      ProcessingTime = DateTime.Now - start
    };
  }
}

public sealed class AnalyticsSubscriber : ISubscriber
{
  private readonly HashSet<string> _subscriptions = new();
  private readonly Dictionary<string, int> _statistics = new(StringComparer.Ordinal);
  private readonly object _statisticsLock = new();

  public string Name => "AnalyticsService";
  public IReadOnlyCollection<string> Subscriptions => _subscriptions;
  public bool Available { get; set; } = true;
  public IReadOnlyDictionary<string, int> Statistics
  {
    get
    {
      lock (_statisticsLock)
      {
        return new Dictionary<string, int>(_statistics, StringComparer.Ordinal);
      }
    }
  }

  public AnalyticsSubscriber(params string[] eventTypes)
  {
    foreach (string eventType in eventTypes) Subscribe(eventType);
  }

  public void Subscribe(string eventType) => _subscriptions.Add(eventType);
  public void Unsubscribe(string eventType) => _subscriptions.Remove(eventType);

  public async Task<SubscriberResult> HandleAsync(
      TripEvent tripEvent,
      CancellationToken cancellationToken = default)
  {
    DateTime start = DateTime.Now;
    if (!Available) throw new InvalidOperationException("AnalyticsService недоступен.");

    await Task.Delay(1500, cancellationToken);
    lock (_statisticsLock)
    {
      _statistics[tripEvent.EventType] =
          _statistics.GetValueOrDefault(tripEvent.EventType) + 1;
    }
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] AnalyticsService → SUCCESS Event={tripEvent.EventType}");
    return new SubscriberResult
    {
      Subscriber = Name,
      Success = true,
      Message = "Статистика события обновлена.",
      Attempts = 1,
      ProcessingTime = DateTime.Now - start
    };
  }
}

public sealed class EventBroker
{
  private readonly object _sync = new();
  private readonly Dictionary<string, List<ISubscriber>> _subscriptions = new(StringComparer.Ordinal);
  private readonly Queue<(TripEvent Event, ISubscriber Subscriber)> _queue = new();

  public string Name { get; }
  public bool Available { get; set; } = true;
  public int QueuedEventCount { get { lock (_sync) return _queue.Count; } }

  public EventBroker(string name)
  {
    Name = name;
  }

  public void Subscribe(ISubscriber subscriber, params string[] eventTypes)
  {
    lock (_sync)
    {
      foreach (string eventType in eventTypes)
      {
        subscriber.Subscribe(eventType);
        if (!_subscriptions.TryGetValue(eventType, out List<ISubscriber>? subscribers))
        {
          subscribers = new List<ISubscriber>();
          _subscriptions[eventType] = subscribers;
        }

        if (!subscribers.Contains(subscriber)) subscribers.Add(subscriber);
      }
    }
  }

  public void Unsubscribe(ISubscriber subscriber, params string[] eventTypes)
  {
    lock (_sync)
    {
      foreach (string eventType in eventTypes)
      {
        subscriber.Unsubscribe(eventType);
        if (_subscriptions.TryGetValue(eventType, out List<ISubscriber>? subscribers))
        {
          subscribers.Remove(subscriber);
        }
      }
    }
  }

  public IReadOnlyList<ISubscriber> GetSubscribers(string eventType)
  {
    lock (_sync)
    {
      return _subscriptions.TryGetValue(eventType, out List<ISubscriber>? subscribers)
          ? subscribers.ToArray()
          : Array.Empty<ISubscriber>();
    }
  }

  public async Task<DeliveryResult> PublishAsync(
      TripEvent tripEvent,
      CancellationToken cancellationToken = default)
  {
    DateTime start = DateTime.Now;
    if (!Available)
    {
      return new DeliveryResult
      {
        BrokerAvailable = false,
        Published = false,
        BrokerName = Name,
        Message = $"Broker {Name} недоступен."
      };
    }

    tripEvent.Validate();
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Broker {Name} → EVENT RECEIVED {tripEvent.EventType} EntityId={tripEvent.EntityId}");

    ISubscriber[] subscribers = GetSubscribers(tripEvent.EventType).ToArray();
    if (subscribers.Length == 0)
    {
      Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Broker {Name} → NO SUBSCRIBERS");
      return new DeliveryResult
      {
        BrokerAvailable = true,
        Published = true,
        BrokerName = Name,
        Message = "Событие принято; подписчиков нет.",
        DeliveryTime = DateTime.Now - start
      };
    }

    Task<SubscriberResult>[] deliveries = subscribers.Select(
        subscriber => DeliverAsync(subscriber, tripEvent, cancellationToken)).ToArray();
    SubscriberResult[] results = await Task.WhenAll(deliveries);
    return new DeliveryResult
    {
      BrokerAvailable = true,
      Published = true,
      BrokerName = Name,
      Message = "Событие доставлено подписчикам.",
      Subscribers = results.ToList(),
      DeliveryTime = DateTime.Now - start
    };
  }

  private async Task<SubscriberResult> DeliverAsync(
      ISubscriber subscriber,
      TripEvent tripEvent,
      CancellationToken cancellationToken)
  {
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Broker {Name} → {subscriber.Name}");
    for (int attempt = 1; attempt <= 3; attempt++)
    {
      try
      {
        if (!subscriber.Available)
        {
          throw new InvalidOperationException($"{subscriber.Name} недоступен.");
        }

        SubscriberResult result = await subscriber.HandleAsync(tripEvent, cancellationToken);
        return new SubscriberResult
        {
          Subscriber = result.Subscriber,
          Success = true,
          Message = result.Message,
          Attempts = attempt,
          ProcessingTime = result.ProcessingTime
        };
      }
      catch (Exception ex)
      {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {subscriber.Name} → UNAVAILABLE/FAIL Attempt={attempt} Error={ex.Message}");
        if (attempt < 3)
        {
          await Task.Delay(100 * attempt, cancellationToken);
        }
        else
        {
          lock (_sync)
          {
            _queue.Enqueue((tripEvent, subscriber));
          }

          return new SubscriberResult
          {
            Subscriber = subscriber.Name,
            Success = false,
            Message = ex.Message,
            Attempts = attempt,
            ProcessingTime = TimeSpan.Zero
          };
        }
      }
    }

    return new SubscriberResult
    {
      Subscriber = subscriber.Name,
      Success = false,
      Message = "Доставка не выполнена.",
      Attempts = 3
    };
  }

  public async Task<IReadOnlyList<SubscriberResult>> RetryPendingAsync(
      ISubscriber subscriber,
      CancellationToken cancellationToken = default)
  {
    List<TripEvent> pendingEvents;
    lock (_sync)
    {
      pendingEvents = new List<TripEvent>();
      int count = _queue.Count;
      for (int i = 0; i < count; i++)
      {
        (TripEvent Event, ISubscriber Subscriber) item = _queue.Dequeue();
        if (ReferenceEquals(item.Subscriber, subscriber))
        {
          pendingEvents.Add(item.Event);
        }
        else
        {
          _queue.Enqueue(item);
        }
      }
    }

    List<SubscriberResult> results = new(pendingEvents.Count);
    foreach (TripEvent tripEvent in pendingEvents)
    {
      results.Add(await DeliverAsync(subscriber, tripEvent, cancellationToken));
    }

    return results;
  }
}

public sealed class Publisher
{
  private readonly EventBroker _primary;
  private readonly EventBroker _secondary;

  public Publisher(EventBroker primary, EventBroker secondary)
  {
    _primary = primary;
    _secondary = secondary;
  }

  public async Task<DeliveryResult> PublishAsync(
      TripEvent tripEvent,
      CancellationToken cancellationToken = default)
  {
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Publisher → PUBLISH Event={tripEvent.EventType}");
    if (_primary.Available)
    {
      DeliveryResult result = await _primary.PublishAsync(tripEvent, cancellationToken);
      if (result.Published) return result;
    }

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Publisher → FAILOVER to {_secondary.Name}");
    if (_secondary.Available)
    {
      return await _secondary.PublishAsync(tripEvent, cancellationToken);
    }

    return new DeliveryResult
    {
      BrokerAvailable = false,
      Published = false,
      BrokerName = "None",
      Message = "Все Broker недоступны."
    };
  }
}

public sealed class PubSubSystem
{
  public EventBroker PrimaryBroker { get; }
  public EventBroker SecondaryBroker { get; }
  public Publisher Publisher { get; }
  public LoggerSubscriber Logger { get; }
  public BookingSubscriber BookingService { get; }
  public NotificationSubscriber NotificationService { get; }
  public AnalyticsSubscriber Analytics { get; }

  public PubSubSystem()
  {
    PrimaryBroker = new EventBroker("PrimaryBroker");
    SecondaryBroker = new EventBroker("SecondaryBroker");
    Publisher = new Publisher(PrimaryBroker, SecondaryBroker);
    Logger = new LoggerSubscriber("BookingCreated", "BookingCancelled", "PaymentCompleted");
    BookingService = new BookingSubscriber("BookingCreated", "BookingCancelled");
    NotificationService = new NotificationSubscriber("BookingCreated", "BookingCancelled", "PaymentCompleted");
    Analytics = new AnalyticsSubscriber();

    SubscribeAll(Logger);
    SubscribeAll(BookingService);
    SubscribeAll(NotificationService);
  }

  private void SubscribeAll(ISubscriber subscriber)
  {
    PrimaryBroker.Subscribe(subscriber, subscriber.Subscriptions.ToArray());
    SecondaryBroker.Subscribe(subscriber, subscriber.Subscriptions.ToArray());
  }

  public DeliveryResult GetStatus()
  {
    return new DeliveryResult
    {
      BrokerAvailable = PrimaryBroker.Available || SecondaryBroker.Available,
      Published = false,
      BrokerName = $"{PrimaryBroker.Name}:{PrimaryBroker.Available}/{SecondaryBroker.Name}:{SecondaryBroker.Available}",
      Message =
          $"Queue Primary={PrimaryBroker.QueuedEventCount}; Queue Secondary={SecondaryBroker.QueuedEventCount}; " +
          $"Logger={Logger.Available}; BookingService={BookingService.Available}; " +
          $"NotificationService={NotificationService.Available}; Analytics={Analytics.Available}",
      Subscribers = new List<SubscriberResult>()
    };
  }

  public void AddAnalyticsSubscriber()
  {
    PrimaryBroker.Subscribe(Analytics, "BookingCreated", "BookingCancelled", "PaymentCompleted");
    SecondaryBroker.Subscribe(Analytics, "BookingCreated", "BookingCancelled", "PaymentCompleted");
  }

  public async Task<IReadOnlyList<SubscriberResult>> RetryPendingAsync(
      ISubscriber subscriber,
      CancellationToken cancellationToken = default)
  {
    IReadOnlyList<SubscriberResult> primaryResults =
        await PrimaryBroker.RetryPendingAsync(subscriber, cancellationToken);
    IReadOnlyList<SubscriberResult> secondaryResults =
        await SecondaryBroker.RetryPendingAsync(subscriber, cancellationToken);
    return primaryResults.Concat(secondaryResults).ToArray();
  }
}
