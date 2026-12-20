using System.Text.Json;
using TouristTrips.Shared;

namespace TouristTrips.Server;

public class RequestHandler
{
  private readonly BusinessLogic _businessLogic;
  private readonly ReplicationCoordinator? _replicationCoordinator;
  private readonly PubSubSystem _pubSub;
  private readonly ConsensusSystem _consensus;

  public RequestHandler(
      BusinessLogic businessLogic,
      ReplicationCoordinator? replicationCoordinator = null,
      PubSubSystem? pubSub = null,
      ConsensusSystem? consensus = null)
  {
    _businessLogic = businessLogic;
    _replicationCoordinator = replicationCoordinator;
    _pubSub = pubSub ?? new PubSubSystem();
    _consensus = consensus ?? new ConsensusSystem();
  }

  public async Task<Response> HandleAsync(string json)
  {
    try
    {
      if (string.IsNullOrWhiteSpace(json))
      {
        return Error("Пустой запрос.");
      }

      Request request =
          JsonSerializer.Deserialize<Request>(
              json,
              new JsonSerializerOptions
              {
                PropertyNameCaseInsensitive = true
              }
          ) ?? throw new JsonException("Некорректный JSON.");

      if (request == null)
      {
        return Error("Некорректный JSON.");
      }

      if (string.IsNullOrWhiteSpace(request.Operation))
      {
        return Error("Операция не указана.");
      }

      Response consensusResponse = await HandleConsensusOperationAsync(request);
      if (consensusResponse != null)
      {
        return consensusResponse;
      }

      if (request.Operation is "CreateEvent" or "RegisterParticipant" or
          "CancelRegistration" or "IssueTicket")
      {
        string value = request.Operation switch
        {
          "CreateEvent" => $"CreateTour:{request.Name}",
          "RegisterParticipant" => $"BookingStatus=Created:{request.BookingId}",
          "CancelRegistration" => $"BookingStatus=Cancelled:{request.BookingId}",
          "IssueTicket" => $"PaymentStatus=Paid:{request.BookingId}",
          _ => request.Operation
        };

        ConsensusResult proposal = _consensus.Propose(value);
        if (!proposal.Achieved)
        {
          return Error(
              $"Операция отклонена: консенсус не достигнут. YES={proposal.YesVotes}; Majority={proposal.Majority}.");
        }
      }

      Response pubSubResponse = await HandlePubSubOperationAsync(request);
      if (pubSubResponse != null)
      {
        return pubSubResponse;
      }

      Response response = _replicationCoordinator is null
          ? await ExecuteAsync(_businessLogic, request)
          : await _replicationCoordinator.HandleAsync(request, ExecuteAsync);
      await PublishTripEventAsync(request, response);
      return response;
    }
    catch (JsonException)
    {
      return Error("Некорректный JSON.");
    }
    catch (Exception ex)
    {
      return Error(
          $"Ошибка обработки запроса: {ex.Message}"
      );
    }
  }

  private static async Task<Response> ExecuteAsync(
      BusinessLogic businessLogic,
      Request request)
  {
    return request.Operation switch
    {
      "GetServerTime" => await GetServerTimeAsync(businessLogic, request),
      "CreateEvent" => await businessLogic.CreateEventAsync(request),
      "RegisterParticipant" => await businessLogic.RegisterParticipantAsync(request),
      "FindBooking" => await businessLogic.FindBookingAsync(request),
      "CancelRegistration" => await businessLogic.CancelRegistrationAsync(request),
      "IssueTicket" => await businessLogic.IssueTicketAsync(request),
      _ => Error($"Неизвестная операция: {request.Operation}")
    };
  }

  private static async Task<Response> GetServerTimeAsync(
      BusinessLogic businessLogic,
      Request request)
  {
    await Task.Delay(250);
    return businessLogic.GetServerTime(request);
  }

  private async Task<Response?> HandleConsensusOperationAsync(Request request)
  {
    await Task.CompletedTask;
    switch (request.Operation)
    {
      case "GetConsensusStatus":
        return Success("Состояние узлов консенсуса.", new
        {
          Nodes = _consensus.Nodes,
          AvailableCount = _consensus.AvailableNodes.Count,
          TotalCount = _consensus.TotalCount,
          Majority = _consensus.Majority,
          Leader = _consensus.Leader,
          Journal = _consensus.Journal
        });
      case "RunLeaderElection":
        ConsensusNode elected = _consensus.ElectLeader();
        return Success($"Лидер выбран: Node {elected.Id}.", new
        {
          Leader = elected,
          Nodes = _consensus.Nodes,
          Journal = _consensus.Journal
        });
      case "SimulateNodeFailure":
        if (request.NodeId is not int nodeId)
        {
          return Error("ID узла не указан.");
        }
        try
        {
          _consensus.MarkHeartbeatTimeout(nodeId);
          return Success($"Отказ узла Node {nodeId} смоделирован.", new
          {
            Leader = _consensus.Leader,
            Nodes = _consensus.Nodes,
            Journal = _consensus.Journal
          });
        }
        catch (Exception ex)
        {
          return Error(ex.Message);
        }
      case "RestoreNode":
        if (request.NodeId is not int restoreId)
        {
          return Error("ID узла не указан.");
        }
        try
        {
          _consensus.RestoreNode(restoreId);
          return Success($"Узел Node {restoreId} восстановлен.", new
          {
            Leader = _consensus.Leader,
            Nodes = _consensus.Nodes,
            Journal = _consensus.Journal
          });
        }
        catch (Exception ex)
        {
          return Error(ex.Message);
        }
      case "SendHeartbeat":
        if (request.NodeId is not int heartbeatId)
        {
          return Error("ID узла не указан.");
        }
        try
        {
          ConsensusNode node = _consensus.Nodes.Single(candidate => candidate.Id == heartbeatId);
          if (node.State != NodeState.Available)
          {
            return Error($"Node {heartbeatId} недоступен: heartbeat timeout.");
          }
          Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Node 1 → HEARTBEAT → Node {heartbeatId}");
          Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Node {heartbeatId} → ALIVE");
          return Success($"Heartbeat от Node {heartbeatId}: ALIVE.", new
          {
            Node = node,
            Journal = _consensus.Journal
          });
        }
        catch (Exception ex)
        {
          return Error(ex.Message);
        }
      case "SetNodeVote":
        if (request.NodeId is not int voteId || request.Vote is not bool vote)
        {
          return Error("ID узла и голос должны быть указаны.");
        }
        try
        {
          _consensus.SetVote(voteId, vote);
          return Success($"Node {voteId} проголосовал {(vote ? "YES" : "NO")}.", new
          {
            Node = _consensus.Nodes.Single(node => node.Id == voteId),
            Journal = _consensus.Journal
          });
        }
        catch (Exception ex)
        {
          return Error(ex.Message);
        }
      case "ProposeConsensusValue":
        if (string.IsNullOrWhiteSpace(request.Value))
        {
          return Error("Предлагаемое значение не указано.");
        }
        ConsensusResult result = _consensus.Propose(request.Value);
        return result.Achieved
            ? Success("CONSENSUS ACHIEVED", new
            {
              result.Value,
              result.YesVotes,
              result.NoVotes,
              result.Majority,
              result.Achieved,
              result.Votes,
              Journal = _consensus.Journal
            })
            : Error($"CONSENSUS NOT ACHIEVED. YES={result.YesVotes}; Majority={result.Majority}.");
      default:
        return null;
    }
  }

  private async Task<Response?> HandlePubSubOperationAsync(Request request)
  {
    await Task.CompletedTask;
    switch (request.Operation)
    {
      case "GetPubSubStatus":
        DeliveryResult status = _pubSub.GetStatus();
        return Success("Состояние Pub/Sub.", new
        {
          status.BrokerAvailable,
          status.BrokerName,
          status.Message
        });
      case "SimulateLoggerFailure":
        _pubSub.Logger.Available = false;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Logger → UNAVAILABLE");
        return Success("Logger недоступен (отказ смоделирован).", new { Subscriber = "Logger", Available = false });
      case "RestoreLogger":
        _pubSub.Logger.Available = true;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Logger → AVAILABLE");
        return await RestoreSubscriberAsync(_pubSub.Logger);
      case "SimulateBookingServiceFailure":
        _pubSub.BookingService.Available = false;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] BookingService → UNAVAILABLE");
        return Success("BookingService недоступен.", new { Subscriber = "BookingService", Available = false });
      case "RestoreBookingService":
        _pubSub.BookingService.Available = true;
        return await RestoreSubscriberAsync(_pubSub.BookingService);
      case "SimulateNotificationFailure":
        _pubSub.NotificationService.Available = false;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] NotificationService → UNAVAILABLE");
        return Success("NotificationService недоступен.", new { Subscriber = "NotificationService", Available = false });
      case "RestoreNotification":
        _pubSub.NotificationService.Available = true;
        return await RestoreSubscriberAsync(_pubSub.NotificationService);
      case "SimulatePrimaryBrokerFailure":
        _pubSub.PrimaryBroker.Available = false;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] PrimaryBroker → UNAVAILABLE");
        return Success("Primary Broker недоступен.", new { Broker = "PrimaryBroker", Available = false });
      case "RestorePrimaryBroker":
        _pubSub.PrimaryBroker.Available = true;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] PrimaryBroker → AVAILABLE");
        return Success("Primary Broker восстановлен.", new { Broker = "PrimaryBroker", Available = true });
      case "SimulateSecondaryBrokerFailure":
        _pubSub.SecondaryBroker.Available = false;
        return Success("Secondary Broker недоступен.", new { Broker = "SecondaryBroker", Available = false });
      case "RestoreSecondaryBroker":
        _pubSub.SecondaryBroker.Available = true;
        return Success("Secondary Broker восстановлен.", new { Broker = "SecondaryBroker", Available = true });
      case "AddAnalyticsSubscriber":
        _pubSub.AddAnalyticsSubscriber();
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Broker → AnalyticsService subscribed");
        return Success("AnalyticsService зарегистрирован.", new
        {
          Subscriber = "AnalyticsService",
          Subscriptions = new[] { "BookingCreated", "BookingCancelled", "PaymentCompleted" }
        });
      case "GetAnalyticsStatistics":
        IReadOnlyDictionary<string, int> statistics = _pubSub.Analytics.Statistics;
        return Success("Статистика AnalyticsService получена.", new
        {
          Subscriber = "AnalyticsService",
          Available = _pubSub.Analytics.Available,
          Subscriptions = _pubSub.Analytics.Subscriptions,
          Statistics = statistics
        });
      default:
        return null;
    }
  }

  private async Task<Response> RestoreSubscriberAsync(ISubscriber subscriber)
  {
    IReadOnlyList<SubscriberResult> retried =
        await _pubSub.RetryPendingAsync(subscriber);
    int delivered = retried.Count(result => result.Success);
    int failed = retried.Count - delivered;
    string message = failed == 0
        ? $"{subscriber.Name} восстановлен. Повторно доставлено событий: {delivered}."
        : $"{subscriber.Name} восстановлен. Доставлено: {delivered}; не доставлено: {failed}.";

    return Success(message, new
    {
      Subscriber = subscriber.Name,
      Available = subscriber.Available,
      DeliveredEvents = delivered,
      FailedEvents = failed,
      Retries = retried
    });
  }

  private async Task PublishTripEventAsync(Request request, Response response)
  {
    if (!response.Success)
    {
      return;
    }

    string? eventType = request.Operation switch
    {
      "RegisterParticipant" => "BookingCreated",
      "CancelRegistration" => "BookingCancelled",
      "IssueTicket" => "PaymentCompleted",
      _ => null
    };
    if (eventType is null)
    {
      return;
    }

    int entityId = GetEntityId(response.Data);
    if (entityId <= 0)
    {
      Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Publisher → PUBLICATION ERROR: некорректный EntityId");
      return;
    }

    TripEvent tripEvent = new()
    {
      EventType = eventType,
      EntityId = entityId,
      Data = new Dictionary<string, object?>
      {
        ["Operation"] = request.Operation,
        ["TouristId"] = request.TouristId,
        ["BookingId"] = request.BookingId
      }
    };

    DeliveryResult delivery = await _pubSub.Publisher.PublishAsync(tripEvent);
    if (!delivery.Published)
    {
      response.Success = false;
      response.Message = $"{response.Message} Pub/Sub: {delivery.Message}";
    }
  }

  private static int GetEntityId(object? data)
  {
    if (data is null)
    {
      return 0;
    }

    if (data is JsonElement element)
    {
      if (element.TryGetProperty("Id", out JsonElement entityIdElement))
      {
        return entityIdElement.TryGetInt32(out int entityIdValue) ? entityIdValue : 0;
      }

      if (element.TryGetProperty("Booking", out JsonElement bookingElement) &&
          bookingElement.TryGetProperty("Id", out JsonElement bookingIdElement))
      {
        return bookingIdElement.TryGetInt32(out int bookingIdValue) ? bookingIdValue : 0;
      }
    }

    System.Reflection.PropertyInfo? idProperty =
        data.GetType().GetProperty("Id");
    if (idProperty?.GetValue(data) is int id)
    {
      return id;
    }

    System.Reflection.PropertyInfo? bookingProperty =
        data.GetType().GetProperty("Booking");
    if (bookingProperty?.GetValue(data) is object booking)
    {
      if (booking.GetType().GetProperty("Id")?.GetValue(booking) is int bookingId)
      {
        return bookingId;
      }
    }

    return 0;
  }

  private static Response Error(string message)
  {
    return new Response
    {
      Success = false,
      Message = message,
      Data = null
    };
  }

  private static Response Success(string message, object? data)
  {
    return new Response
    {
      Success = true,
      Message = message,
      Data = data
    };
  }
}