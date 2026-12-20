namespace TouristTrips.Server;

public static class ServerConfiguration
{
  public static string GetAppMode()
  {
    return Environment.GetEnvironmentVariable("APP_MODE")?.Trim() ?? "default";
  }
}
