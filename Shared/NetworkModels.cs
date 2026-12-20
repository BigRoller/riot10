namespace TouristTrips.Shared;

public class Request
{
  public string? Operation { get; set; }

  public int? NodeId { get; set; }

  public bool? Vote { get; set; }

  public string? Value { get; set; }

  public int? TouristId { get; set; }

  public int? TourId { get; set; }

  public int? HotelId { get; set; }

  public int? BookingId { get; set; }

  public string? Name { get; set; }

  public string? Country { get; set; }

  public decimal? Price { get; set; }

  public int? AvailablePlaces { get; set; }
}

public class Response
{
  public bool Success { get; set; }

  public string Message { get; set; } = "";

  public object? Data { get; set; }

  public string? Instance { get; set; }
}