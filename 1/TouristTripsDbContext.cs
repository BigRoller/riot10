using Microsoft.EntityFrameworkCore;
using TouristTrips.Shared;

namespace TouristTrips.Server;

public class TouristTripsDbContext : DbContext
{
  public TouristTripsDbContext(DbContextOptions<TouristTripsDbContext> options)
      : base(options)
  {
  }

  public DbSet<Tourist> Tourists => Set<Tourist>();
  public DbSet<Tour> Tours => Set<Tour>();
  public DbSet<Hotel> Hotels => Set<Hotel>();
  public DbSet<Booking> Bookings => Set<Booking>();
  public DbSet<Payment> Payments => Set<Payment>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Tourist>().HasKey(x => x.Id);
    modelBuilder.Entity<Tour>().HasKey(x => x.Id);
    modelBuilder.Entity<Hotel>().HasKey(x => x.Id);
    modelBuilder.Entity<Booking>().HasKey(x => x.Id);
    modelBuilder.Entity<Payment>().HasKey(x => x.Id);

    modelBuilder.Entity<Booking>()
        .HasOne<Tourist>()
        .WithMany()
        .HasForeignKey(x => x.TouristId)
        .OnDelete(DeleteBehavior.Restrict);
    modelBuilder.Entity<Booking>()
        .HasOne<Tour>()
        .WithMany()
        .HasForeignKey(x => x.TourId)
        .OnDelete(DeleteBehavior.Restrict);
    modelBuilder.Entity<Booking>()
        .HasOne<Hotel>()
        .WithMany()
        .HasForeignKey(x => x.HotelId)
        .OnDelete(DeleteBehavior.Restrict);
    modelBuilder.Entity<Payment>()
        .HasOne<Booking>()
        .WithMany()
        .HasForeignKey(x => x.BookingId)
        .OnDelete(DeleteBehavior.Restrict);

    modelBuilder.Entity<Tour>().Property(x => x.Price).HasColumnType("decimal(18,2)");
    modelBuilder.Entity<Payment>().Property(x => x.Amount).HasColumnType("decimal(18,2)");
  }
}

public sealed class TouristTripsDbContextFactory : IDbContextFactory<TouristTripsDbContext>
{
  private readonly DbContextOptions<TouristTripsDbContext> _options;

  public TouristTripsDbContextFactory(DbContextOptions<TouristTripsDbContext> options)
  {
    _options = options;
  }

  public TouristTripsDbContext CreateDbContext() => new(_options);

  public Task<TouristTripsDbContext> CreateDbContextAsync(
      CancellationToken cancellationToken = default)
  {
    cancellationToken.ThrowIfCancellationRequested();
    return Task.FromResult(CreateDbContext());
  }
}

public static class TouristTripsDatabase
{
  public static async Task InitializeAsync(
      IDbContextFactory<TouristTripsDbContext> contextFactory)
  {
    await using TouristTripsDbContext context =
        await contextFactory.CreateDbContextAsync();
    await context.Database.EnsureCreatedAsync();

    if (await context.Tourists.AnyAsync() ||
        await context.Tours.AnyAsync() ||
        await context.Hotels.AnyAsync())
    {
      return;
    }

    context.Tourists.AddRange(
        new Tourist { Name = "Иван Иванов", Phone = "+375291111111" },
        new Tourist { Name = "Петр Петров", Phone = "+375292222222" });
    context.Tours.AddRange(
        new Tour
        {
          Name = "Отдых в Турции",
          Country = "Turkey",
          Price = 1200,
          AvailablePlaces = 1
        },
        new Tour
        {
          Name = "Путешествие в Италию",
          Country = "Italy",
          Price = 1500,
          AvailablePlaces = 1
        });
    context.Hotels.AddRange(
        new Hotel { Name = "Sea Hotel", Country = "Turkey", Stars = 5 },
        new Hotel { Name = "Roma Hotel", Country = "Italy", Stars = 4 });

    await context.SaveChangesAsync();
  }
}
