using Microsoft.EntityFrameworkCore;
using TouristTrips.Shared;

namespace TouristTrips.Server;

public enum DatabaseTransactionMode
{
  WithoutTransaction,
  WithTransaction
}

public class BusinessLogic
{
  private readonly IDbContextFactory<TouristTripsDbContext> _contextFactory;
  private readonly DatabaseTransactionMode _mode;

  public BusinessLogic(
      IDbContextFactory<TouristTripsDbContext> contextFactory,
      DatabaseTransactionMode mode = DatabaseTransactionMode.WithoutTransaction)
  {
    _contextFactory = contextFactory;
    _mode = mode;
  }

  public DatabaseTransactionMode Mode => _mode;

  public static string GetModeMenuText()
  {
    return """
    Выберите режим работы с базой данных:
    1. Без транзакции
    2. С транзакцией
    """;
  }

  public static DatabaseTransactionMode ParseMode(string? value)
  {
    return value switch
    {
      "2" => DatabaseTransactionMode.WithTransaction,
      _ => DatabaseTransactionMode.WithoutTransaction
    };
  }

  public Response GetServerTime(Request request)
  {
    return Success(
        "Время сервера получено.",
        new
        {
          ServerTime = DateTime.UtcNow,
          DelayMs = 250
        });
  }

  public async Task<Response> CreateEventAsync(Request request)
  {
    if (string.IsNullOrWhiteSpace(request.Name))
    {
      return Error("Название тура не указано.");
    }

    if (string.IsNullOrWhiteSpace(request.Country))
    {
      return Error("Страна не указана.");
    }

    if (request.Price is null or <= 0)
    {
      return Error("Цена должна быть больше 0.");
    }

    if (request.AvailablePlaces is null or <= 0)
    {
      return Error("Количество мест должно быть больше 0.");
    }

    await using TouristTripsDbContext context =
        await _contextFactory.CreateDbContextAsync();
    Tour tour = new()
    {
      Name = request.Name,
      Country = request.Country,
      Price = request.Price.Value,
      AvailablePlaces = request.AvailablePlaces.Value
    };
    context.Tours.Add(tour);
    await context.SaveChangesAsync();

    return Success($"Тур создан. ID тура: {tour.Id}", tour);
  }

  public async Task<Response> RegisterParticipantAsync(Request request)
  {
    await Task.Delay(1000);
    if (request.TouristId is null or <= 0)
    {
      return Error("Некорректный ID туриста.");
    }

    if (request.TourId is null or <= 0)
    {
      return Error("Некорректный ID тура.");
    }

    if (request.HotelId is null or <= 0)
    {
      return Error("Некорректный ID отеля.");
    }

    await using TouristTripsDbContext context =
        await _contextFactory.CreateDbContextAsync();
    await using var transaction = _mode == DatabaseTransactionMode.WithTransaction
        ? await context.Database.BeginTransactionAsync()
        : null;

    try
    {
      int affectedRows = await context.Tours
          .Where(x => x.Id == request.TourId.Value && x.AvailablePlaces > 0)
          .ExecuteUpdateAsync(update => update
              .SetProperty(x => x.AvailablePlaces, x => x.AvailablePlaces - 1));

      if (affectedRows == 0)
      {
        bool tourExists = await context.Tours
            .AnyAsync(x => x.Id == request.TourId.Value);
        return Error(tourExists ? "Свободных мест нет." : "Тур не найден.");
      }

      Booking booking = new()
      {
        TouristId = request.TouristId.Value,
        TourId = request.TourId.Value,
        HotelId = request.HotelId.Value,
        Status = "Created"
      };
      context.Bookings.Add(booking);
      await context.SaveChangesAsync();

      if (transaction is not null)
      {
        await transaction.CommitAsync();
      }

      return Success($"Регистрация выполнена. ID бронирования: {booking.Id}", booking);
    }
    catch
    {
      if (transaction is not null)
      {
        await transaction.RollbackAsync();
      }

      throw;
    }
  }

  public async Task<Response> FindBookingAsync(Request request)
  {
    if (request.BookingId is null or <= 0)
    {
      return Error("Некорректный ID бронирования.");
    }

    await using TouristTripsDbContext context =
        await _contextFactory.CreateDbContextAsync();
    Booking? booking = await context.Bookings
        .AsNoTracking()
        .FirstOrDefaultAsync(x => x.Id == request.BookingId.Value);

    return booking is null
        ? Error("Бронирование не найдено.")
        : Success("Бронирование найдено.", booking);
  }

  public async Task<Response> CancelRegistrationAsync(Request request)
  {
    if (request.BookingId is null or <= 0)
    {
      return Error("Некорректный ID бронирования.");
    }

    await using TouristTripsDbContext context =
        await _contextFactory.CreateDbContextAsync();
    await using var transaction = _mode == DatabaseTransactionMode.WithTransaction
        ? await context.Database.BeginTransactionAsync()
        : null;

    try
    {
      Booking? booking = await context.Bookings
          .FirstOrDefaultAsync(x => x.Id == request.BookingId.Value);

      if (booking is null)
      {
        return Error("Бронирование не найдено.");
      }

      if (booking.Status == "Cancelled")
      {
        return Error("Бронирование уже отменено.");
      }

      int affectedRows = await context.Tours
          .Where(x => x.Id == booking.TourId)
          .ExecuteUpdateAsync(update => update
              .SetProperty(x => x.AvailablePlaces, x => x.AvailablePlaces + 1));
      if (affectedRows == 0)
      {
        return Error("Тур для бронирования не найден.");
      }

      booking.Status = "Cancelled";
      await context.SaveChangesAsync();

      if (transaction is not null)
      {
        await transaction.CommitAsync();
      }

      return Success("Бронирование отменено.", booking);
    }
    catch
    {
      if (transaction is not null)
      {
        await transaction.RollbackAsync();
      }

      throw;
    }
  }

  public async Task<Response> IssueTicketAsync(Request request)
  {
    if (request.BookingId is null or <= 0)
    {
      return Error("Некорректный ID бронирования.");
    }

    await using TouristTripsDbContext context =
        await _contextFactory.CreateDbContextAsync();
    await using var transaction = _mode == DatabaseTransactionMode.WithTransaction
        ? await context.Database.BeginTransactionAsync()
        : null;

    try
    {
      Booking? booking = await context.Bookings
          .FirstOrDefaultAsync(x => x.Id == request.BookingId.Value);
      if (booking is null)
      {
        return Error("Бронирование не найдено.");
      }

      if (booking.Status == "Cancelled")
      {
        return Error("Нельзя оформить билет для отменённого бронирования.");
      }

      if (booking.TicketIssued)
      {
        return Error("Билет уже выдан.");
      }

      Tour? tour = await context.Tours
          .AsNoTracking()
          .FirstOrDefaultAsync(x => x.Id == booking.TourId);
      if (tour is null)
      {
        return Error("Тур не найден.");
      }

      Payment payment = new()
      {
        BookingId = booking.Id,
        Amount = tour.Price,
        Status = "Completed"
      };
      context.Payments.Add(payment);
      booking.TicketIssued = true;
      await context.SaveChangesAsync();

      if (transaction is not null)
      {
        await transaction.CommitAsync();
      }

      return Success("Билет успешно оформлен.", new { Booking = booking, Payment = payment });
    }
    catch
    {
      if (transaction is not null)
      {
        await transaction.RollbackAsync();
      }

      throw;
    }
  }

  private static Response Success(string message, object? data)
  {
    return new Response { Success = true, Message = message, Data = data };
  }

  private static Response Error(string message)
  {
    return new Response { Success = false, Message = message, Data = null };
  }
}
