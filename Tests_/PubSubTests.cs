using TouristTrips.Server;

namespace TouristTrips.Tests;

public class PubSubTests
{
  [Fact]
  public void Event_CreatesWithRequiredFields()
  {
    TripEvent tripEvent = new()
    {
      EventType = "BookingCreated",
      EntityId = 15
    };

    tripEvent.Validate();
    Assert.Equal("BookingCreated", tripEvent.EventType);
    Assert.Equal(15, tripEvent.EntityId);
    Assert.NotEqual(default, tripEvent.Timestamp);
  }

  [Fact]
  public void Publisher_DeliversEventToSubscribedSubscriber()
  {
    PubSubSystem system = new();
    TripEvent tripEvent = new() { EventType = "BookingCreated", EntityId = 1 };

    DeliveryResult result = system.Publisher.PublishAsync(tripEvent).GetAwaiter().GetResult();

    Assert.True(result.Published);
    Assert.Contains(result.Subscribers, x => x.Subscriber == "Logger");
  }

  [Fact]
  public void Broker_DoesNotDeliverToUnsubscribedSubscriber()
  {
    EventBroker broker = new("TestBroker");
    TestSubscriber subscriber = new("TestSubscriber", "PaymentCompleted");
    broker.Subscribe(subscriber, "PaymentCompleted");

    IReadOnlyList<ISubscriber> subscribers =
        broker.GetSubscribers("BookingCreated");

    Assert.DoesNotContain(subscribers, x => x.Name == "TestSubscriber");
  }

  [Fact]
  public void Broker_DeliversOneEventToSeveralSubscribers()
  {
    EventBroker broker = new("TestBroker");
    TestSubscriber first = new("First", "BookingCreated");
    TestSubscriber second = new("Second", "BookingCreated");
    broker.Subscribe(first, "BookingCreated");
    broker.Subscribe(second, "BookingCreated");

    DeliveryResult result = broker.PublishAsync(
        new TripEvent { EventType = "BookingCreated", EntityId = 2 }).GetAwaiter().GetResult();

    Assert.Equal(2, result.Subscribers.Count);
  }

  [Fact]
  public void Broker_ContinuesWhenSubscriberIsUnavailable()
  {
    EventBroker broker = new("TestBroker");
    TestSubscriber unavailable = new("Unavailable", "BookingCreated") { Available = false };
    TestSubscriber available = new("Available", "BookingCreated");
    broker.Subscribe(unavailable, "BookingCreated");
    broker.Subscribe(available, "BookingCreated");

    DeliveryResult result = broker.PublishAsync(
        new TripEvent { EventType = "BookingCreated", EntityId = 3 }).GetAwaiter().GetResult();

    Assert.Contains(result.Subscribers, x => x.Subscriber == "Available" && x.Success);
    Assert.Contains(result.Subscribers, x => x.Subscriber == "Unavailable" && !x.Success);
  }

  [Fact]
  public async Task Broker_RedeliversFailedEventAfterSubscriberRecovery()
  {
    EventBroker broker = new("TestBroker");
    TestSubscriber subscriber = new("Unavailable", "BookingCreated") { Available = false };
    broker.Subscribe(subscriber, "BookingCreated");

    DeliveryResult initialResult = await broker.PublishAsync(
        new TripEvent { EventType = "BookingCreated", EntityId = 8 });

    Assert.False(initialResult.Subscribers.Single().Success);
    Assert.Equal(1, broker.QueuedEventCount);

    subscriber.Available = true;
    IReadOnlyList<SubscriberResult> retryResults =
        await broker.RetryPendingAsync(subscriber);

    Assert.Single(retryResults);
    Assert.True(retryResults[0].Success);
    Assert.Equal(0, broker.QueuedEventCount);
  }

  [Fact]
  public void Broker_SupportsMultipleEventTypes()
  {
    EventBroker broker = new("TestBroker");
    TestSubscriber subscriber = new("Multi", "BookingCreated", "BookingCancelled", "PaymentCompleted");
    broker.Subscribe(subscriber, "BookingCreated", "BookingCancelled", "PaymentCompleted");

    Assert.Equal(1, broker.GetSubscribers("BookingCreated").Count);
    Assert.Equal(1, broker.GetSubscribers("BookingCancelled").Count);
    Assert.Equal(1, broker.GetSubscribers("PaymentCompleted").Count);
  }

  [Fact]
  public void Publisher_FallsBackToSecondaryBroker()
  {
    EventBroker primary = new("Primary") { Available = false };
    EventBroker secondary = new("Secondary");
    TestSubscriber subscriber = new("Subscriber", "BookingCancelled");
    secondary.Subscribe(subscriber, "BookingCancelled");
    Publisher publisher = new(primary, secondary);

    DeliveryResult result = publisher.PublishAsync(
        new TripEvent { EventType = "BookingCancelled", EntityId = 4 }).GetAwaiter().GetResult();

    Assert.True(result.Published);
    Assert.Equal("Secondary", result.BrokerName);
  }

  [Fact]
  public void AnalyticsSubscriber_CanBeAddedWithoutChangingPublisher()
  {
    PubSubSystem system = new();
    system.AddAnalyticsSubscriber();

    DeliveryResult result = system.Publisher.PublishAsync(
        new TripEvent { EventType = "PaymentCompleted", EntityId = 5 }).GetAwaiter().GetResult();

    Assert.Contains(result.Subscribers, x => x.Subscriber == "AnalyticsService");
  }

  [Fact]
  public void AnalyticsSubscriber_ReturnsCollectedStatistics()
  {
    PubSubSystem system = new();
    system.AddAnalyticsSubscriber();

    system.Publisher.PublishAsync(
        new TripEvent { EventType = "BookingCreated", EntityId = 7 }).GetAwaiter().GetResult();

    Assert.Equal(1, system.Analytics.Statistics["BookingCreated"]);
  }

  [Fact]
  public void UnknownEventType_IsRejected()
  {
    EventBroker broker = new("TestBroker");
    TripEvent tripEvent = new() { EventType = "UnknownEvent", EntityId = 6 };

    Assert.Throws<ArgumentException>(() => tripEvent.Validate());
  }

  private sealed class TestSubscriber : ISubscriber
  {
    private readonly HashSet<string> _subscriptions = new();

    public TestSubscriber(string name, params string[] eventTypes)
    {
      Name = name;
      foreach (string eventType in eventTypes) Subscribe(eventType);
    }

    public string Name { get; }
    public IReadOnlyCollection<string> Subscriptions => _subscriptions;
    public bool Available { get; set; } = true;
    public void Subscribe(string eventType) => _subscriptions.Add(eventType);
    public void Unsubscribe(string eventType) => _subscriptions.Remove(eventType);

    public Task<SubscriberResult> HandleAsync(
        TripEvent tripEvent,
        CancellationToken cancellationToken = default)
    {
      if (!Available)
      {
        throw new InvalidOperationException($"{Name} недоступен.");
      }

      return Task.FromResult(new SubscriberResult
      {
        Subscriber = Name,
        Success = true,
        Message = "OK",
        Attempts = 1,
        ProcessingTime = TimeSpan.FromMilliseconds(1)
      });
    }
  }
}
