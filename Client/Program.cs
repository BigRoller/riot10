using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using TouristTrips.Shared;

string host = Environment.GetEnvironmentVariable("SERVER_HOST") ?? "127.0.0.1";
int port = int.TryParse(
    Environment.GetEnvironmentVariable("SERVER_PORT"),
    out int configuredPort)
    ? configuredPort
    : 5000;

Console.OutputEncoding = Encoding.UTF8;

while (true)
{
  Console.WriteLine();
  Console.WriteLine("=================================");
  Console.WriteLine("       ТУРИСТИЧЕСКИЕ ПОЕЗДКИ");
  Console.WriteLine("=================================");
  Console.WriteLine("1. Создать тур");
  Console.WriteLine("2. Зарегистрировать туриста");
  Console.WriteLine("3. Найти бронирование");
  Console.WriteLine("4. Отменить бронирование");
  Console.WriteLine("5. Выдать билет");
  Console.WriteLine("6. Отправить неизвестную операцию");
  Console.WriteLine("7. Показать время сервера");
  Console.WriteLine("8. Синхронизация времени");
  Console.WriteLine("9. Состояние Primary и Replica");
  Console.WriteLine("10. Смоделировать отказ Primary");
  Console.WriteLine("11. Восстановить Primary");
  Console.WriteLine("12. Синхронизировать Primary из Replica");
  Console.WriteLine("13. Синхронизировать Replica из Primary");
  Console.WriteLine("14. Смоделировать отказ Replica");
  Console.WriteLine("15. Восстановить Replica");
  Console.WriteLine("16. Состояние Pub/Sub");
  Console.WriteLine("17. Смоделировать отказ Logger");
  Console.WriteLine("18. Восстановить Logger");
  Console.WriteLine("19. Смоделировать отказ Primary Broker");
  Console.WriteLine("20. Восстановить Primary Broker");
  Console.WriteLine("21. Подключить AnalyticsService");
  Console.WriteLine("22. Смоделировать отказ NotificationService");
  Console.WriteLine("23. Восстановить NotificationService");
  Console.WriteLine("24. Получить статистику AnalyticsService");
  Console.WriteLine("25. Смоделировать отказ BookingService");
  Console.WriteLine("26. Восстановить BookingService");
  Console.WriteLine("27. Состояние узлов консенсуса");
  Console.WriteLine("28. Повторно выбрать лидера");
  Console.WriteLine("29. Смоделировать отказ узла");
  Console.WriteLine("30. Восстановить узел");
  Console.WriteLine("31. Отправить heartbeat");
  Console.WriteLine("32. Установить голос узла");
  Console.WriteLine("33. Предложить значение консенсуса");
  Console.WriteLine("34. Журнал консенсуса");
  Console.WriteLine("0. Выход");
  Console.WriteLine();

  Console.Write("Выберите операцию: ");

  string? choice = Console.ReadLine();

  if (choice == "0")
  {
    break;
  }

  if (choice == "7")
  {
    await ShowServerTimeAsync();
    continue;
  }

  if (choice == "8")
  {
    await SynchronizeClientClockAsync();
    continue;
  }

  Request? request = CreateRequest(choice);

  if (request == null)
  {
    Console.WriteLine(
        "Некорректный пункт меню."
    );

    continue;
  }

  try
  {
    using TcpClient client = new();

    Console.WriteLine(
        "Подключение к серверу..."
    );

    await client.ConnectAsync(
        host,
        port
    );

    Console.WriteLine(
        "Подключение установлено."
    );

    using NetworkStream stream =
        client.GetStream();

    string json =
        JsonSerializer.Serialize(request);

    Console.WriteLine();
    Console.WriteLine(
        $"Отправка: {json}"
    );

    await SendMessageAsync(
        stream,
        json
    );

    string? responseJson =
        await ReceiveMessageAsync(stream);

    if (responseJson == null)
    {
      Console.WriteLine(
          "Сервер закрыл соединение."
      );


      continue;
    }

    Response? response =
        JsonSerializer.Deserialize<Response>(
            responseJson,
            new JsonSerializerOptions
            {
              PropertyNameCaseInsensitive = true
            });

    if (response == null)
    {
      Console.WriteLine(
          "Получен некорректный ответ."
      );

      continue;
    }

    Console.WriteLine();
    Console.WriteLine("========== ОТВЕТ ==========");

    if (response.Success)
    {
      Console.WriteLine(
          $"Успех: {response.Message}"
      );
    }
    else
    {
      Console.WriteLine(
          $"Ошибка: {response.Message}"
      );
    }

    if (!string.IsNullOrWhiteSpace(response.Instance))
    {
      Console.WriteLine($"Использованный экземпляр: {response.Instance}");
    }

    if (response.Data != null)
    {
      Console.WriteLine();
      Console.WriteLine("Данные:");

      Console.WriteLine(
          JsonSerializer.Serialize(
              response.Data,
              new JsonSerializerOptions
              {
                WriteIndented = true
              }
          )
      );
    }

    Console.WriteLine(
        "==========================="
    );
  }
  catch (SocketException)
  {
    Console.WriteLine();
    Console.WriteLine(
        "ОШИБКА: сервер недоступен."
    );
  }
  catch (IOException)
  {
    Console.WriteLine();
    Console.WriteLine(
        "ОШИБКА: ошибка сетевого взаимодействия."
    );
  }
  catch (Exception ex)
  {
    Console.WriteLine();
    Console.WriteLine(
        $"ОШИБКА: {ex.Message}"
    );
  }
}

static Request? CreateRequest(string? choice)
{
  switch (choice)
  {
    case "27":
      return new Request { Operation = "GetConsensusStatus" };
    case "28":
      return new Request { Operation = "RunLeaderElection" };
    case "29":
      {
        Console.Write("ID узла (1-5): ");
        int.TryParse(Console.ReadLine(), out int nodeId);
        return new Request { Operation = "SimulateNodeFailure", NodeId = nodeId };
      }
    case "30":
      {
        Console.Write("ID узла (1-5): ");
        int.TryParse(Console.ReadLine(), out int nodeId);
        return new Request { Operation = "RestoreNode", NodeId = nodeId };
      }
    case "31":
      {
        Console.Write("ID узла (1-5): ");
        int.TryParse(Console.ReadLine(), out int nodeId);
        return new Request { Operation = "SendHeartbeat", NodeId = nodeId };
      }
    case "32":
      {
        Console.Write("ID узла (1-5): ");
        int.TryParse(Console.ReadLine(), out int nodeId);
        Console.Write("Голос YES/NO: ");
        string? voteText = Console.ReadLine();
        if (!bool.TryParse(voteText, out bool vote))
        {
          vote = string.Equals(voteText, "YES", StringComparison.OrdinalIgnoreCase);
        }
        return new Request { Operation = "SetNodeVote", NodeId = nodeId, Vote = vote };
      }
    case "33":
      {
        Console.Write("Новое значение BookingStatus: ");
        string? value = Console.ReadLine();
        return new Request { Operation = "ProposeConsensusValue", Value = value };
      }
    case "34":
      return new Request { Operation = "GetConsensusStatus" };
    case "9":
      return new Request { Operation = "GetReplicationStatus" };
    case "10":
      return new Request { Operation = "SimulatePrimaryFailure" };
    case "11":
      return new Request { Operation = "RestorePrimary" };
    case "12":
      return new Request { Operation = "SynchronizePrimary" };
    case "13":
      return new Request { Operation = "SynchronizeReplica" };
    case "14":
      return new Request { Operation = "SimulateReplicaFailure" };
    case "15":
      return new Request { Operation = "RestoreReplica" };
    case "16":
      return new Request { Operation = "GetPubSubStatus" };
    case "17":
      return new Request { Operation = "SimulateLoggerFailure" };
    case "18":
      return new Request { Operation = "RestoreLogger" };
    case "19":
      return new Request { Operation = "SimulatePrimaryBrokerFailure" };
    case "20":
      return new Request { Operation = "RestorePrimaryBroker" };
    case "21":
      return new Request { Operation = "AddAnalyticsSubscriber" };
    case "22":
      return new Request { Operation = "SimulateNotificationFailure" };
    case "23":
      return new Request { Operation = "RestoreNotification" };
    case "24":
      return new Request { Operation = "GetAnalyticsStatistics" };
    case "25":
      return new Request { Operation = "SimulateBookingServiceFailure" };
    case "26":
      return new Request { Operation = "RestoreBookingService" };
    // Создание тура
    case "1":
      {
        Console.Write("Название тура: ");
        string? name = Console.ReadLine();

        Console.Write("Страна: ");
        string? country = Console.ReadLine();

        Console.Write("Цена: ");
        string? priceText = Console.ReadLine();

        Console.Write("Количество мест: ");
        string? placesText = Console.ReadLine();

        if (!decimal.TryParse(
                priceText,
                out decimal price))
        {
          return new Request
          {
            Operation = "CreateEvent",
            Name = name,
            Country = country,
            Price = -1,
            AvailablePlaces = 0
          };
        }

        if (!int.TryParse(
                placesText,
                out int places))
        {
          return new Request
          {
            Operation = "CreateEvent",
            Name = name,
            Country = country,
            Price = price,
            AvailablePlaces = 0
          };
        }

        return new Request
        {
          Operation = "CreateEvent",
          Name = name,
          Country = country,
          Price = price,
          AvailablePlaces = places
        };
      }

    // Регистрация туриста
    case "2":
      {
        Console.Write("ID туриста: ");

        int.TryParse(
            Console.ReadLine(),
            out int touristId
        );

        Console.Write("ID тура: ");

        int.TryParse(
            Console.ReadLine(),
            out int tourId
        );

        Console.Write("ID отеля: ");

        int.TryParse(
            Console.ReadLine(),
            out int hotelId
        );

        return new Request
        {
          Operation = "RegisterParticipant",
          TouristId = touristId,
          TourId = tourId,
          HotelId = hotelId
        };
      }

    // Поиск бронирования
    case "3":
      {
        Console.Write("ID бронирования: ");

        int.TryParse(
            Console.ReadLine(),
            out int bookingId
        );

        return new Request
        {
          Operation = "FindBooking",
          BookingId = bookingId
        };
      }

    // Отмена бронирования
    case "4":
      {
        Console.Write("ID бронирования: ");

        int.TryParse(
            Console.ReadLine(),
            out int bookingId
        );

        return new Request
        {
          Operation = "CancelRegistration",
          BookingId = bookingId
        };
      }

    // Выдача билета
    case "5":
      {
        Console.Write("ID бронирования: ");

        int.TryParse(
            Console.ReadLine(),
            out int bookingId
        );

        return new Request
        {
          Operation = "IssueTicket",
          BookingId = bookingId
        };
      }

    // Неизвестная операция
    case "6":
      {
        return new Request
        {
          Operation = "UnknownOperation"
        };
      }

    default:
      return null;
  }
}

static async Task SendMessageAsync(
    NetworkStream stream,
    string message)
{
  byte[] data =
      Encoding.UTF8.GetBytes(message);

  byte[] length =
      BitConverter.GetBytes(data.Length);

  await stream.WriteAsync(length);

  await stream.WriteAsync(data);
}

static async Task<string?> ReceiveMessageAsync(
    NetworkStream stream)
{
  byte[] lengthBuffer = new byte[4];

  bool received =
      await ReadExactlyAsync(
          stream,
          lengthBuffer
      );

  if (!received)
  {
    return null;
  }

  int length =
      BitConverter.ToInt32(lengthBuffer);

  if (length <= 0 ||
      length > 1_000_000)
  {
    throw new InvalidDataException(
        "Некорректный размер ответа."
    );
  }

  byte[] data = new byte[length];

  received =
      await ReadExactlyAsync(
          stream,
          data
      );

  if (!received)
  {
    return null;
  }

  return Encoding.UTF8.GetString(data);
}

static async Task<bool> ReadExactlyAsync(
    NetworkStream stream,
    byte[] buffer)
{
  int offset = 0;

  while (offset < buffer.Length)
  {
    int count =
        await stream.ReadAsync(
            buffer.AsMemory(offset)
        );

    if (count == 0)
    {
      return false;
    }

    offset += count;
  }

  return true;
}

static async Task ShowServerTimeAsync()
{
  DateTime clientLocalTime = DateTime.UtcNow + TimeSpan.FromSeconds(7);

  Console.WriteLine();
  Console.WriteLine("Серверное время:");

  Response response = await SendRequestAndReceiveAsync(
      new Request
      {
        Operation = "GetServerTime"
      }
  );

  DateTime serverTime = ExtractServerTime(response);

  Console.WriteLine($"Local time: {clientLocalTime:HH:mm:ss}");
  Console.WriteLine($"Server time: {serverTime:HH:mm:ss}");
  Console.WriteLine($"Difference: {(serverTime - clientLocalTime):g}");
}

static async Task SynchronizeClientClockAsync()
{
  TimeSpan clockOffset = TimeSpan.FromSeconds(7);
  DateTime localTime = DateTime.UtcNow + clockOffset;

  DateTime requestTime = DateTime.UtcNow;

  Response response = await SendRequestAndReceiveAsync(
      new Request
      {
        Operation = "GetServerTime"
      }
  );

  DateTime responseTime = DateTime.UtcNow;

  DateTime serverTime = ExtractServerTime(response);
  TimeSpan rtt = responseTime - requestTime;
  TimeSpan estimatedDelay = TimeSpan.FromMilliseconds(rtt.TotalMilliseconds / 2);
  TimeSpan offset = serverTime - localTime;
  DateTime correctedTime = localTime + offset;

  Console.WriteLine();
  Console.WriteLine("=== СИНХРОНИЗАЦИЯ ВРЕМЕНИ ===");
  Console.WriteLine($"Local time: {localTime:HH:mm:ss.fff}");
  Console.WriteLine($"Server time: {serverTime:HH:mm:ss.fff}");
  Console.WriteLine($"Difference before sync: {offset:c}");
  Console.WriteLine($"RTT: {rtt:c}");
  Console.WriteLine($"Estimated delay: {estimatedDelay:c}");
  Console.WriteLine($"Calculated offset: {offset:c}");
  Console.WriteLine($"Corrected time: {correctedTime:HH:mm:ss.fff}");
  Console.WriteLine($"Difference after sync: {(correctedTime - serverTime):c}");
}

static async Task<Response> SendRequestAndReceiveAsync(Request request)
{
  string host =
      Environment.GetEnvironmentVariable("SERVER_HOST") ?? "127.0.0.1";
  int port =
      int.TryParse(
          Environment.GetEnvironmentVariable("SERVER_PORT"),
          out int configuredPort)
          ? configuredPort
          : 5000;

  using TcpClient client = new();

  await client.ConnectAsync(host, port);

  using NetworkStream stream = client.GetStream();

  string json = JsonSerializer.Serialize(request);
  await SendMessageAsync(stream, json);

  string? responseJson = await ReceiveMessageAsync(stream);

  if (responseJson == null)
  {
    return new Response
    {
      Success = false,
      Message = "Сервер закрыл соединение.",
      Data = null
    };
  }

  Response? response = JsonSerializer.Deserialize<Response>(
      responseJson,
      new JsonSerializerOptions
      {
        PropertyNameCaseInsensitive = true
      }
  );

  return response ?? new Response
  {
    Success = false,
    Message = "Получен некорректный ответ.",
    Data = null
  };
}

static DateTime ExtractServerTime(Response response)
{
  if (response.Data is JsonElement element &&
      element.ValueKind == JsonValueKind.Object &&
      element.TryGetProperty("ServerTime", out JsonElement serverTimeElement) &&
      serverTimeElement.TryGetDateTime(out DateTime serverTime))
  {
    return serverTime;
  }

  return DateTime.UtcNow;
}