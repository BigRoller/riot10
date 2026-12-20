using TouristTrips.Server;

namespace TouristTrips.Tests;

public class ServerConfigurationTests
{
  [Fact]
  public void GetAppMode_DefaultValue_IsUsedWhenVariableIsMissing()
  {
    string? previous = Environment.GetEnvironmentVariable("APP_MODE");

    try
    {
      Environment.SetEnvironmentVariable("APP_MODE", null);
      Assert.Equal("default", ServerConfiguration.GetAppMode());
    }
    finally
    {
      Environment.SetEnvironmentVariable("APP_MODE", previous);
    }
  }

  [Fact]
  public void GetAppMode_KubernetesValue_IsReturned()
  {
    string? previous = Environment.GetEnvironmentVariable("APP_MODE");

    try
    {
      Environment.SetEnvironmentVariable("APP_MODE", "kubernetes");
      Assert.Equal("kubernetes", ServerConfiguration.GetAppMode());
    }
    finally
    {
      Environment.SetEnvironmentVariable("APP_MODE", previous);
    }
  }
}
