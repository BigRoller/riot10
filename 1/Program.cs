using TouristTrips.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

const int defaultPort = 5000;

string appMode =
    ServerConfiguration.GetAppMode();
Console.WriteLine($"Application mode: {appMode}");
Console.WriteLine($"Pod name: {Environment.GetEnvironmentVariable("POD_NAME") ?? Environment.MachineName}");

int port = int.TryParse(
    Environment.GetEnvironmentVariable("SERVER_PORT"),
    out int configuredPort)
    ? configuredPort
    : defaultPort;

string selectedMode =
    Environment.GetEnvironmentVariable("SERVER_MODE") ?? "1";

DatabaseTransactionMode mode =
    BusinessLogic.ParseMode(selectedMode);

Console.WriteLine();
Console.WriteLine($"Активный режим: {mode}");
Console.WriteLine();

string primaryConnectionString =
    Environment.GetEnvironmentVariable("PRIMARY_DB_CONNECTION")
    ?? "Server=localhost,1433;Database=RIOT;User Id=sa;Password=Change_me_123;TrustServerCertificate=True;";
string replicaConnectionString =
    Environment.GetEnvironmentVariable("REPLICA_DB_CONNECTION")
    ?? "Server=localhost,1434;Database=RIOT_Replica;User Id=sa;Password=Change_me_123;TrustServerCertificate=True;";

DbContextOptions<TouristTripsDbContext> primaryOptions =
    new DbContextOptionsBuilder<TouristTripsDbContext>()
        .UseSqlServer(primaryConnectionString)
        .Options;
DbContextOptions<TouristTripsDbContext> replicaOptions =
    new DbContextOptionsBuilder<TouristTripsDbContext>()
        .UseSqlServer(replicaConnectionString)
        .Options;
TouristTripsDbContextFactory primaryFactory = new(primaryOptions);
TouristTripsDbContextFactory replicaFactory = new(replicaOptions);
await InitializeDatabaseWithRetryAsync(primaryFactory, "primary");
await InitializeDatabaseWithRetryAsync(replicaFactory, "replica");

BusinessLogic businessLogic =
    new(primaryFactory, mode);
ReplicationCoordinator replicationCoordinator =
    new(primaryFactory, replicaFactory, mode);
await replicationCoordinator.InitializeAsync();

RequestHandler requestHandler =
    new(businessLogic, replicationCoordinator, new PubSubSystem(), new ConsensusSystem());

TcpServer server =
    new(port, requestHandler);

await server.StartAsync();

static async Task InitializeDatabaseWithRetryAsync(
    TouristTripsDbContextFactory factory,
    string name)
{
    const int attempts = 20;

    for (int attempt = 1; attempt <= attempts; attempt++)
    {
        try
        {
            await TouristTripsDatabase.InitializeAsync(factory);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] База данных {name} готова.");
            return;
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[{DateTime.Now:HH:mm:ss}] База данных {name} ещё недоступна " +
                $"(попытка {attempt}/{attempts}): {ex.Message}");

            if (attempt == attempts)
            {
                throw new InvalidOperationException(
                    $"Не удалось подключиться к базе данных {name}.",
                    ex);
            }

            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}