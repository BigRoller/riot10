using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using System.Data.Common;
using TouristTrips.Shared;

namespace TouristTrips.Server;

public sealed class ReplicationCoordinator
{
  private static readonly HashSet<string> MutatingOperations =
  [
    "CreateEvent",
    "RegisterParticipant",
    "CancelRegistration",
    "IssueTicket"
  ];

  private readonly IDbContextFactory<TouristTripsDbContext> _primaryFactory;
  private readonly IDbContextFactory<TouristTripsDbContext> _replicaFactory;
  private readonly BusinessLogic _primaryLogic;
  private readonly BusinessLogic _replicaLogic;
  private readonly SemaphoreSlim _requestLock = new(1, 1);
  private bool _primaryAvailable = true;
  private bool _replicaAvailable = true;
  private bool _primaryNeedsRecoverySync;

  public ReplicationCoordinator(
      IDbContextFactory<TouristTripsDbContext> primaryFactory,
      IDbContextFactory<TouristTripsDbContext> replicaFactory,
      DatabaseTransactionMode mode = DatabaseTransactionMode.WithoutTransaction)
  {
    _primaryFactory = primaryFactory;
    _replicaFactory = replicaFactory;
    _primaryLogic = new BusinessLogic(primaryFactory, mode);
    _replicaLogic = new BusinessLogic(replicaFactory, mode);
  }

  public async Task InitializeAsync()
  {
    await using TouristTripsDbContext replica =
        await _replicaFactory.CreateDbContextAsync();
    await replica.Database.EnsureCreatedAsync();
    await SynchronizeAsync(_primaryFactory, _replicaFactory);
    Console.WriteLine("[Replication] Initial Primary → Replica synchronization SUCCESS");
  }

  public async Task<Response> HandleAsync(
      Request request,
      Func<BusinessLogic, Request, Task<Response>> executeAsync)
  {
    bool requiresExclusiveAccess =
        request.Operation is not ("FindBooking" or "GetServerTime");
    if (requiresExclusiveAccess)
    {
      await _requestLock.WaitAsync();
    }

    try
    {
      switch (request.Operation)
      {
        case "GetReplicationStatus":
          return await CreateStatusResponseAsync();
        case "SimulatePrimaryFailure":
          _primaryAvailable = false;
          Console.WriteLine("[Primary] State changed to UNAVAILABLE (simulated)");
          return Success("Primary недоступен (отказ смоделирован).", new { Primary = "UNAVAILABLE" });
        case "RestorePrimary":
          _primaryAvailable = true;
          _primaryNeedsRecoverySync = true;
          Console.WriteLine("[Primary] State changed to AVAILABLE; starting recovery synchronization");
          Response recoverySync = await SynchronizePrimaryFromReplicaAsync();
          if (recoverySync.Success)
          {
            return Success("Primary восстановлен и автоматически синхронизирован с Replica.", new
            {
              Primary = "AVAILABLE",
              RecoverySynchronizationRequired = false
            });
          }

          Console.WriteLine($"[Recovery] Automatic synchronization deferred: {recoverySync.Message}");
          return Success($"Primary восстановлен, но автоматическая синхронизация не выполнена: {recoverySync.Message}", new
          {
            Primary = "AVAILABLE",
            RecoverySynchronizationRequired = true,
            SynchronizationError = recoverySync.Message
          });
        case "SimulateReplicaFailure":
          _replicaAvailable = false;
          Console.WriteLine("[Replica] State changed to UNAVAILABLE (simulated)");
          return Success("Replica недоступна (отказ смоделирован).", new { Replica = "UNAVAILABLE" });
        case "RestoreReplica":
          _replicaAvailable = true;
          Console.WriteLine("[Replica] State changed to AVAILABLE");
          return Success("Replica восстановлена.", new { Replica = "AVAILABLE" });
        case "SynchronizePrimary":
          return await SynchronizePrimaryFromReplicaAsync();
        case "SynchronizeReplica":
          return await SynchronizeReplicaFromPrimaryAsync();
      }

      bool usePrimary = _primaryAvailable &&
          (!_primaryNeedsRecoverySync || !_replicaAvailable);
      bool useReplica = _replicaAvailable;
      if (!usePrimary && !useReplica)
      {
        return Error("Оба экземпляра данных недоступны.");
      }

      string instance = usePrimary ? "Primary" : "Replica";
      BusinessLogic logic = usePrimary ? _primaryLogic : _replicaLogic;
      Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {instance} → CHECK: AVAILABLE");
      if (!usePrimary)
      {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Failover → Request redirected to Replica");
      }

      Response response;
      try
      {
        response = await executeAsync(logic, request);
      }
      catch (Exception ex)
      {
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {instance} → ERROR: {ex.Message}");
        if (usePrimary)
        {
          _primaryAvailable = false;
          if (_replicaAvailable)
          {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Failover → START");
            try
            {
              response = await executeAsync(_replicaLogic, request);
              instance = "Replica";
              Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replica → SUCCESS");
            }
            catch (Exception replicaException)
            {
              _replicaAvailable = false;
              return Error($"Primary и Replica недоступны: {replicaException.Message}");
            }
          }
          else
          {
            return Error($"Primary недоступен, Replica недоступна. {ex.Message}");
          }
        }
        else
        {
          _replicaAvailable = false;
          return Error($"Replica недоступна: {ex.Message}");
        }
      }

      response.Instance = instance;
      if (response.Success && instance == "Primary" &&
          MutatingOperations.Contains(request.Operation ?? ""))
      {
        if (!_replicaAvailable)
        {
          response.Message += " Репликация не выполнена: Replica недоступна.";
        }
        else
        {
          try
          {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replication → START");
            await SynchronizeAsync(_primaryFactory, _replicaFactory);
            _replicaAvailable = true;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replica → UPDATE: SUCCESS");
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replication → SUCCESS");
          }
          catch (Exception ex)
          {
            _replicaAvailable = false;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Replication → FAIL: {ex.Message}");
            response.Message += $" Репликация не выполнена: {ex.Message}";
          }
        }
      }

      Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {instance} → {(response.Success ? "SUCCESS" : "FAIL")}");
      return response;
    }
    finally
    {
      if (requiresExclusiveAccess)
      {
        _requestLock.Release();
      }
    }
  }

  private async Task<Response> SynchronizePrimaryFromReplicaAsync()
  {
    if (!_primaryAvailable)
    {
      return Error("Primary недоступен. Сначала восстановите Primary.");
    }

    if (!_replicaAvailable)
    {
      return Error("Невозможно синхронизировать Primary: Replica недоступна.");
    }

    try
    {
      await SynchronizeAsync(_replicaFactory, _primaryFactory);
      _primaryNeedsRecoverySync = false;
      Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Recovery → Replica → Primary synchronization SUCCESS");
      return Success("Primary синхронизирован с Replica.", new { Source = "Replica", Target = "Primary" });
    }
    catch (Exception ex)
    {
      return Error($"Ошибка синхронизации Primary: {ex.Message}");
    }
  }

  private async Task<Response> SynchronizeReplicaFromPrimaryAsync()
  {
    if (!_primaryAvailable || _primaryNeedsRecoverySync)
    {
      return Error("Невозможно синхронизировать Replica: Primary недоступен или ожидает восстановления.");
    }

    try
    {
      await SynchronizeAsync(_primaryFactory, _replicaFactory);
      _replicaAvailable = true;
      Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Primary → Replica synchronization SUCCESS");
      return Success("Replica синхронизирована с Primary.", new { Source = "Primary", Target = "Replica" });
    }
    catch (Exception ex)
    {
      _replicaAvailable = false;
      return Error($"Ошибка синхронизации Replica: {ex.Message}");
    }
  }

  private async Task<Response> CreateStatusResponseAsync()
  {
    bool primaryReachable = await ProbeAsync(_primaryFactory, _primaryAvailable);
    bool replicaReachable = await ProbeAsync(_replicaFactory, _replicaAvailable);
    _primaryAvailable = primaryReachable;
    _replicaAvailable = replicaReachable;

    string? primaryData = primaryReachable ? await GetDataSignatureAsync(_primaryFactory) : null;
    string? replicaData = replicaReachable ? await GetDataSignatureAsync(_replicaFactory) : null;
    bool? consistent = primaryData is null || replicaData is null
        ? null
        : primaryData == replicaData;

    return Success("Состояние экземпляров данных.", new
    {
      Primary = primaryReachable ? "AVAILABLE" : "UNAVAILABLE",
      Replica = replicaReachable ? "AVAILABLE" : "UNAVAILABLE",
      ActiveInstance = primaryReachable && (!_primaryNeedsRecoverySync || !replicaReachable)
          ? "Primary"
          : replicaReachable ? "Replica" : "None",
      RecoverySynchronizationRequired = _primaryNeedsRecoverySync,
      DataConsistent = consistent
    });
  }

  private static async Task<bool> ProbeAsync(
      IDbContextFactory<TouristTripsDbContext> factory,
      bool markedAvailable)
  {
    if (!markedAvailable)
    {
      return false;
    }

    try
    {
      await using TouristTripsDbContext context = await factory.CreateDbContextAsync();
      return await context.Database.CanConnectAsync();
    }
    catch (Exception ex)
    {
      Console.WriteLine($"[Database health check] UNAVAILABLE: {ex.Message}");
      return false;
    }
  }

  private static async Task<string> GetDataSignatureAsync(
      IDbContextFactory<TouristTripsDbContext> factory)
  {
    await using TouristTripsDbContext context = await factory.CreateDbContextAsync();
    var snapshot = new
    {
      Tourists = await context.Tourists.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
      Tours = await context.Tours.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
      Hotels = await context.Hotels.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
      Bookings = await context.Bookings.AsNoTracking().OrderBy(x => x.Id).ToListAsync(),
      Payments = await context.Payments.AsNoTracking().OrderBy(x => x.Id).ToListAsync()
    };
    return System.Text.Json.JsonSerializer.Serialize(snapshot);
  }

  private static async Task SynchronizeAsync(
      IDbContextFactory<TouristTripsDbContext> sourceFactory,
      IDbContextFactory<TouristTripsDbContext> targetFactory)
  {
    await using TouristTripsDbContext source = await sourceFactory.CreateDbContextAsync();
    List<Tourist> tourists = await source.Tourists.AsNoTracking().ToListAsync();
    List<Tour> tours = await source.Tours.AsNoTracking().ToListAsync();
    List<Hotel> hotels = await source.Hotels.AsNoTracking().ToListAsync();
    List<Booking> bookings = await source.Bookings.AsNoTracking().ToListAsync();
    List<Payment> payments = await source.Payments.AsNoTracking().ToListAsync();

    await using TouristTripsDbContext target = await targetFactory.CreateDbContextAsync();
    await using IDbContextTransaction transaction = await target.Database.BeginTransactionAsync();

    await target.Payments.ExecuteDeleteAsync();
    await target.Bookings.ExecuteDeleteAsync();
    await target.Tourists.ExecuteDeleteAsync();
    await target.Tours.ExecuteDeleteAsync();
    await target.Hotels.ExecuteDeleteAsync();

    await InsertWithIdentityAsync(target, "Tourists", target.Tourists, tourists);
    await InsertWithIdentityAsync(target, "Tours", target.Tours, tours);
    await InsertWithIdentityAsync(target, "Hotels", target.Hotels, hotels);
    await InsertWithIdentityAsync(target, "Bookings", target.Bookings, bookings);
    await InsertPaymentsAsync(target, payments);
    await transaction.CommitAsync();
  }

  private static async Task InsertPaymentsAsync(
      TouristTripsDbContext context,
      List<Payment> payments)
  {
    if (!context.Database.IsSqlServer())
    {
      await InsertWithIdentityAsync(context, "Payments", context.Payments, payments);
      return;
    }

    if (payments.Count == 0)
    {
      await context.Database.ExecuteSqlRawAsync(
          "DBCC CHECKIDENT ('[dbo].[Payments]', RESEED, 0)");
      return;
    }

    bool connectionOpened = false;
    bool identityInsertEnabled = false;
    try
    {
      await context.Database.OpenConnectionAsync();
      connectionOpened = true;

      await using DbCommand command = context.Database.GetDbConnection().CreateCommand();
      command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
      command.CommandText = "SET IDENTITY_INSERT [dbo].[Payments] ON";
      await command.ExecuteNonQueryAsync();
      identityInsertEnabled = true;

      try
      {
        foreach (Payment payment in payments)
        {
          command.Parameters.Clear();
          command.CommandText =
              "INSERT INTO [dbo].[Payments] ([Id], [BookingId], [Amount], [Status]) " +
              "VALUES (@Id, @BookingId, @Amount, @Status)";
          AddParameter(command, "@Id", DbType.Int32, payment.Id);
          AddParameter(command, "@BookingId", DbType.Int32, payment.BookingId);
          AddParameter(command, "@Amount", DbType.Decimal, payment.Amount);
          AddParameter(command, "@Status", DbType.String, payment.Status);
          await command.ExecuteNonQueryAsync();
        }
      }
      finally
      {
        if (identityInsertEnabled)
        {
          command.Parameters.Clear();
          command.CommandText = "SET IDENTITY_INSERT [dbo].[Payments] OFF";
          await command.ExecuteNonQueryAsync();
          identityInsertEnabled = false;
        }
      }

      int maxId = payments.Max(payment => payment.Id);
      command.CommandText = $"DBCC CHECKIDENT ('[dbo].[Payments]', RESEED, {maxId})";
      await command.ExecuteNonQueryAsync();
    }
    finally
    {
      if (identityInsertEnabled)
      {
        await context.Database.ExecuteSqlRawAsync(
            "SET IDENTITY_INSERT [dbo].[Payments] OFF");
      }

      if (connectionOpened)
      {
        await context.Database.CloseConnectionAsync();
      }
    }
  }

  private static void AddParameter(
      DbCommand command,
      string name,
      DbType type,
      object value)
  {
    DbParameter parameter = command.CreateParameter();
    parameter.ParameterName = name;
    parameter.DbType = type;
    parameter.Value = value;
    command.Parameters.Add(parameter);
  }

  private static async Task InsertWithIdentityAsync<TEntity>(
      TouristTripsDbContext context,
      string tableName,
      DbSet<TEntity> set,
      List<TEntity> entities)
      where TEntity : class
  {
    bool isSqlServer = context.Database.IsSqlServer();
    if (entities.Count == 0)
    {
      if (isSqlServer)
      {
        string emptyTableReseedCommand = tableName switch
        {
          "Tourists" => "DBCC CHECKIDENT ('[dbo].[Tourists]', RESEED, 0)",
          "Tours" => "DBCC CHECKIDENT ('[dbo].[Tours]', RESEED, 0)",
          "Hotels" => "DBCC CHECKIDENT ('[dbo].[Hotels]', RESEED, 0)",
          "Bookings" => "DBCC CHECKIDENT ('[dbo].[Bookings]', RESEED, 0)",
          "Payments" => "DBCC CHECKIDENT ('[dbo].[Payments]', RESEED, 0)",
          _ => throw new ArgumentOutOfRangeException(nameof(tableName), tableName, "Unknown table.")
        };
        await context.Database.ExecuteSqlRawAsync(emptyTableReseedCommand);
      }

      return;
    }

    (string Enable, string Disable)? identityInsertCommands = tableName switch
    {
      "Tourists" => ("SET IDENTITY_INSERT [dbo].[Tourists] ON", "SET IDENTITY_INSERT [dbo].[Tourists] OFF"),
      "Tours" => ("SET IDENTITY_INSERT [dbo].[Tours] ON", "SET IDENTITY_INSERT [dbo].[Tours] OFF"),
      "Hotels" => ("SET IDENTITY_INSERT [dbo].[Hotels] ON", "SET IDENTITY_INSERT [dbo].[Hotels] OFF"),
      "Bookings" => ("SET IDENTITY_INSERT [dbo].[Bookings] ON", "SET IDENTITY_INSERT [dbo].[Bookings] OFF"),
      "Payments" => ("SET IDENTITY_INSERT [dbo].[Payments] ON", "SET IDENTITY_INSERT [dbo].[Payments] OFF"),
      _ => null
    };
    bool connectionOpened = false;
    bool identityInsertEnabled = false;
    try
    {
      if (isSqlServer)
      {
        if (identityInsertCommands is null)
        {
          throw new ArgumentOutOfRangeException(nameof(tableName), tableName, "Unknown table.");
        }

        await context.Database.OpenConnectionAsync();
        connectionOpened = true;
        await context.Database.ExecuteSqlRawAsync(identityInsertCommands.Value.Enable);
        identityInsertEnabled = true;
      }

      set.AddRange(entities);
      await context.SaveChangesAsync();
    }
    finally
    {
      try
      {
        if (identityInsertEnabled)
        {
          await context.Database.ExecuteSqlRawAsync(identityInsertCommands!.Value.Disable);
        }
      }
      finally
      {
        if (connectionOpened)
        {
          await context.Database.CloseConnectionAsync();
        }
      }
    }

    if (isSqlServer)
    {
      System.Reflection.PropertyInfo idProperty =
          typeof(TEntity).GetProperty("Id")
          ?? throw new InvalidOperationException($"{typeof(TEntity).Name} has no Id property.");
      int maxId = entities.Count == 0
          ? 0
          : entities.Max(entity => (int)(idProperty.GetValue(entity) ?? 0));
      string reseedCommand =
          $"DBCC CHECKIDENT ('[dbo].[{tableName}]', RESEED, {maxId})";
      await context.Database.ExecuteSqlRawAsync(reseedCommand);
    }
  }

  private static Response Success(string message, object? data) =>
      new() { Success = true, Message = message, Data = data };

  private static Response Error(string message) =>
      new() { Success = false, Message = message };
}
