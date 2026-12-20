namespace TouristTrips.Shared;

public class Tourist
{
  public int Id { get; set; }
  public string Name { get; set; } = "";
  public string Phone { get; set; } = "";
}

public class Tour
{
  public int Id { get; set; }
  public string Name { get; set; } = "";
  public string Country { get; set; } = "";
  public decimal Price { get; set; }
  public int AvailablePlaces { get; set; }
}

public class Hotel
{
  public int Id { get; set; }
  public string Name { get; set; } = "";
  public string Country { get; set; } = "";
  public int Stars { get; set; }
}

public class Booking
{
  public int Id { get; set; }
  public int TouristId { get; set; }
  public int TourId { get; set; }
  public int HotelId { get; set; }
  public string Status { get; set; } = "Created";
  public bool TicketIssued { get; set; }
}

public class Payment
{
  public int Id { get; set; }
  public int BookingId { get; set; }
  public decimal Amount { get; set; }
  public string Status { get; set; } = "Pending";
}