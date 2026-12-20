using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TouristTrips.Server;
using TouristTrips.Shared;

namespace TouristTrips.Tests;

public class SynchronizationTests
{
  [Fact]
  public async Task ConcurrentRequests_CannotBookTheSameLastPlace()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(1);
    BusinessLogic logic = new(database.Factory, DatabaseTransactionMode.WithTransaction);

    Task<Response> first = logic.RegisterParticipantAsync(CreateBookingRequest(1));
    Task<Response> second = logic.RegisterParticipantAsync(CreateBookingRequest(2));
    Response[] responses = await Task.WhenAll(first, second);

    Assert.Single(responses.Where(x => x.Success));
    await using TouristTripsDbContext context = database.Factory.CreateDbContext();
    Assert.Equal(0, await context.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
    Assert.Single(await context.Bookings.ToListAsync());
  }

  [Fact]
  public async Task Registration_CreatesBookingAndDecreasesPlaces()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(2);
    BusinessLogic logic = new(database.Factory, DatabaseTransactionMode.WithTransaction);

    Response response = await logic.RegisterParticipantAsync(CreateBookingRequest(1));

    Assert.True(response.Success);
    await using TouristTripsDbContext context = database.Factory.CreateDbContext();
    Assert.Equal(1, await context.Bookings.CountAsync());
    Assert.Equal(1, await context.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
  }

  [Fact]
  public async Task BookingCanBeCreatedAndCancelled_AndPlaceIsReleased()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(2);
    BusinessLogic logic = new(database.Factory, DatabaseTransactionMode.WithTransaction);

    Response registration = await logic.RegisterParticipantAsync(CreateBookingRequest(1));
    Assert.True(registration.Success, registration.Message);

    int bookingId;
    await using (TouristTripsDbContext context = database.Factory.CreateDbContext())
    {
      Booking booking = await context.Bookings.SingleAsync();
      Assert.Equal("Created", booking.Status);
      bookingId = booking.Id;
    }

    Response cancellation = await logic.CancelRegistrationAsync(
        new Request { Operation = "CancelRegistration", BookingId = bookingId });

    Assert.True(cancellation.Success, cancellation.Message);
    await using TouristTripsDbContext finalContext = database.Factory.CreateDbContext();
    Assert.Equal("Cancelled", (await finalContext.Bookings.SingleAsync()).Status);
    Assert.Equal(999, await finalContext.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
  }

  [Fact]
  public async Task Commit_PersistsBookingAndAvailablePlaces()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(2);
    BusinessLogic logic = new(database.Factory, DatabaseTransactionMode.WithTransaction);
    Response response = await logic.RegisterParticipantAsync(CreateBookingRequest(1));
    Assert.True(response.Success);

    await using TouristTripsDbContext freshContext = database.Factory.CreateDbContext();
    Assert.Equal(1, await freshContext.Bookings.CountAsync());
    Assert.Equal(1, await freshContext.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
  }

  [Fact]
  public async Task Rollback_DoesNotLeavePartialChanges_WhenBookingInsertFails()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(2);
    BusinessLogic logic = new(database.Factory, DatabaseTransactionMode.WithTransaction);

    await Assert.ThrowsAsync<DbUpdateException>(
        () => logic.RegisterParticipantAsync(CreateBookingRequest(1, hotelId: 999)));

    await using TouristTripsDbContext freshContext = database.Factory.CreateDbContext();
    Assert.Empty(await freshContext.Bookings.ToListAsync());
    Assert.Equal(2, await freshContext.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
  }

  [Fact]
  public async Task NonTransactionalRegistration_LeavesCommittedSeatUpdateIfBookingFails()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(2);
    BusinessLogic logic = new(database.Factory, DatabaseTransactionMode.WithoutTransaction);

    await Assert.ThrowsAsync<DbUpdateException>(
        () => logic.RegisterParticipantAsync(CreateBookingRequest(1, hotelId: 999)));

    await using TouristTripsDbContext freshContext = database.Factory.CreateDbContext();
    Assert.Empty(await freshContext.Bookings.ToListAsync());
    Assert.Equal(1, await freshContext.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
  }

  [Fact]
  public async Task GetServerTime_ReturnsValidTimestamp()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(1);
    BusinessLogic logic = new(database.Factory);

    Response response = logic.GetServerTime(new Request());

    Assert.True(response.Success);
    DateTime serverTime = ExtractServerTime(response);
    Assert.NotEqual(default, serverTime);
    Assert.InRange(serverTime, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
  }

  [Fact]
  public async Task Initialize_CreatesMatchingPrimaryAndReplica()
  {
    await using TestDatabase primary = await TestDatabase.CreateAsync(3);
    await using TestDatabase replica = await TestDatabase.CreateAsync(1);
    ReplicationCoordinator coordinator = new(primary.Factory, replica.Factory);
    RequestHandler handler = new(new BusinessLogic(primary.Factory), coordinator);
    await coordinator.InitializeAsync();

    Response response = await handler.HandleAsync("{\"Operation\":\"GetReplicationStatus\"}");

    Assert.True(response.Success);
    Assert.True(GetProperty<bool>(response.Data, "DataConsistent"));
    await using TouristTripsDbContext replicaContext = replica.Factory.CreateDbContext();
    Assert.Equal(3, await replicaContext.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());
  }

  [Fact]
  public async Task SuccessfulPrimaryMutation_IsReplicatedToReplica()
  {
    await using TestDatabase primary = await TestDatabase.CreateAsync(2);
    await using TestDatabase replica = await TestDatabase.CreateAsync(1);
    ReplicationCoordinator coordinator = new(primary.Factory, replica.Factory);
    RequestHandler handler = new(new BusinessLogic(primary.Factory), coordinator);
    await coordinator.InitializeAsync();

    Response response = await handler.HandleAsync(
        "{\"Operation\":\"RegisterParticipant\",\"TouristId\":1,\"TourId\":1,\"HotelId\":1}");

    Assert.True(response.Success);
    Assert.Equal("Primary", response.Instance);
    await using TouristTripsDbContext primaryContext = primary.Factory.CreateDbContext();
    await using TouristTripsDbContext replicaContext = replica.Factory.CreateDbContext();
    Assert.Equal(1, await primaryContext.Bookings.CountAsync());
    Assert.Equal(1, await replicaContext.Bookings.CountAsync());
    Assert.Equal(
        await primaryContext.Tours.Where(x => x.Id == 1).Select(x => x.AvailablePlaces).SingleAsync(),
        await replicaContext.Tours.Where(x => x.Id == 1).Select(x => x.AvailablePlaces).SingleAsync());
  }

  [Fact]
  public async Task FailoverWritesToReplica_AndRestoredPrimarySynchronizesAutomatically()
  {
    await using TestDatabase primary = await TestDatabase.CreateAsync(2);
    await using TestDatabase replica = await TestDatabase.CreateAsync(1);
    ReplicationCoordinator coordinator = new(primary.Factory, replica.Factory);
    RequestHandler handler = new(new BusinessLogic(primary.Factory), coordinator);
    await coordinator.InitializeAsync();

    Assert.True((await handler.HandleAsync("{\"Operation\":\"SimulatePrimaryFailure\"}")).Success);
    Response failedOverWrite = await handler.HandleAsync(
        "{\"Operation\":\"RegisterParticipant\",\"TouristId\":1,\"TourId\":1,\"HotelId\":1}");

    Assert.True(failedOverWrite.Success);
    Assert.Equal("Replica", failedOverWrite.Instance);
    await using (TouristTripsDbContext primaryContext = primary.Factory.CreateDbContext())
    {
      Assert.Empty(await primaryContext.Bookings.ToListAsync());
    }

    Response restoreResponse = await handler.HandleAsync("{\"Operation\":\"RestorePrimary\"}");
    Assert.True(restoreResponse.Success, restoreResponse.Message);
    Assert.False(GetProperty<bool>(restoreResponse.Data, "RecoverySynchronizationRequired"));

    await using TouristTripsDbContext restoredContext = primary.Factory.CreateDbContext();
    Assert.Single(await restoredContext.Bookings.ToListAsync());
    Assert.Equal(1, await restoredContext.Tours
        .Where(x => x.Id == 1)
        .Select(x => x.AvailablePlaces)
        .SingleAsync());

    Response status = await handler.HandleAsync("{\"Operation\":\"GetReplicationStatus\"}");
    Assert.True(GetProperty<bool>(status.Data, "DataConsistent"));

    Assert.True((await handler.HandleAsync("{\"Operation\":\"SimulateReplicaFailure\"}")).Success);
    Response primaryWrite = await handler.HandleAsync(
        "{\"Operation\":\"RegisterParticipant\",\"TouristId\":2,\"TourId\":1,\"HotelId\":1}");

    Assert.True(primaryWrite.Success, primaryWrite.Message);
    Assert.Equal("Primary", primaryWrite.Instance);
    Assert.Contains("Репликация не выполнена", primaryWrite.Message);
    Assert.Equal(2, await restoredContext.Bookings.CountAsync());
  }

  [Fact]
  public async Task RequestsFailClearly_WhenBothInstancesAreUnavailable()
  {
    await using TestDatabase primary = await TestDatabase.CreateAsync(1);
    await using TestDatabase replica = await TestDatabase.CreateAsync(1);
    ReplicationCoordinator coordinator = new(primary.Factory, replica.Factory);
    RequestHandler handler = new(new BusinessLogic(primary.Factory), coordinator);
    await coordinator.InitializeAsync();

    await handler.HandleAsync("{\"Operation\":\"SimulatePrimaryFailure\"}");
    await handler.HandleAsync("{\"Operation\":\"SimulateReplicaFailure\"}");
    Response response = await handler.HandleAsync(
        "{\"Operation\":\"FindBooking\",\"BookingId\":1}");

    Assert.False(response.Success);
    Assert.Contains("оба экземпляра", response.Message, StringComparison.OrdinalIgnoreCase);
  }

  [Fact]
  public async Task InvalidJson_ReturnsClearError()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(1);
    RequestHandler handler = new(
        new BusinessLogic(database.Factory),
        replicationCoordinator: null);

    Response response = await handler.HandleAsync("{invalid");

    Assert.False(response.Success);
    Assert.Equal("Некорректный JSON.", response.Message);
  }

  [Fact]
  public async Task UnknownOperation_ReturnsClearError()
  {
    await using TestDatabase database = await TestDatabase.CreateAsync(1);
    RequestHandler handler = new(
        new BusinessLogic(database.Factory),
        replicationCoordinator: null);

    Response response = await handler.HandleAsync("{\"Operation\":\"UnknownOperation\"}");

    Assert.False(response.Success);
    Assert.Contains("Неизвестная операция", response.Message);
  }

  private static T GetProperty<T>(object? value, string propertyName)
  {
    var property = value?.GetType().GetProperty(propertyName);
    Assert.NotNull(property);
    return Assert.IsType<T>(property!.GetValue(value));
  }

  private static Request CreateBookingRequest(int touristId, int hotelId = 1)
  {
    return new Request
    {
      Operation = "RegisterParticipant",
      TouristId = touristId,
      TourId = 1,
      HotelId = hotelId
    };
  }

  private static DateTime ExtractServerTime(Response response)
  {
    if (response.Data is not null)
    {
      var prop = response.Data.GetType().GetProperty("ServerTime");
      if (prop?.PropertyType == typeof(DateTime))
      {
        return (DateTime)prop.GetValue(response.Data)!;
      }
    }

    throw new InvalidOperationException("В ответе отсутствует ServerTime.");
  }

  private sealed class TestDatabase : IAsyncDisposable
  {
    private readonly SqliteConnection _anchorConnection;

    private TestDatabase(
        SqliteConnection anchorConnection,
        TouristTripsDbContextFactory factory)
    {
      _anchorConnection = anchorConnection;
      Factory = factory;
    }

    public TouristTripsDbContextFactory Factory { get; }

    public static async Task<TestDatabase> CreateAsync(int availablePlaces)
    {
      string connectionString =
          $"Data Source=TouristTripsTests-{Guid.NewGuid()};Mode=Memory;Cache=Shared;Default Timeout=30";
      SqliteConnection anchorConnection = new(connectionString);
      await anchorConnection.OpenAsync();

      DbContextOptions<TouristTripsDbContext> options =
          new DbContextOptionsBuilder<TouristTripsDbContext>()
              .UseSqlite(connectionString)
              .Options;
      TouristTripsDbContextFactory factory = new(options);
      TestDatabase database = new(anchorConnection, factory);
      await TouristTripsDatabase.InitializeAsync(factory);

      await using TouristTripsDbContext context = factory.CreateDbContext();
      Tour tour = await context.Tours.SingleAsync(x => x.Id == 1);
      tour.AvailablePlaces = availablePlaces;
      await context.SaveChangesAsync();

      return database;
    }

    public ValueTask DisposeAsync() => _anchorConnection.DisposeAsync();
  }
}
