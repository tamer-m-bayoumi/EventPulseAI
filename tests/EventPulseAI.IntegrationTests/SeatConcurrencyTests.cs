using System.Collections.Concurrent;
using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.Bookings;
using EventPulseAI.Domain.Entities;
using EventPulseAI.Domain.Enums;
using EventPulseAI.Infrastructure.Notifications;
using EventPulseAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EventPulseAI.IntegrationTests
{
    public class SeatConcurrencyTests
    {
        private static AppDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: $"EventPulseTest_{Guid.NewGuid()}")
                .Options;
            return new AppDbContext(options);
        }

        [Fact]
        public async Task FiftyConcurrentUsers_RacingForSameSeat_AllowsOnlyOneWinner()
        {
            // Arrange: Seed an Event with 1 VIP seat
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Test Org", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Test Arena", City = "Dubai", TotalCapacity = 1 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Concert", Category = "Music" };
            var targetSeat = new Seat { EventId = ev.Id, Section = "VIP", Row = "A", Number = "1", Price = 500m, Status = SeatStatus.Available };

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(targetSeat);
            await db.SaveChangesAsync();

            var atomicLockService = new ThreadSafeInMemorySeatLockService();
            var fakeNotifier = new NoOpSeatNotifier();

            // Act: Simulate 50 users clicking Seat A1 at the exact same millisecond
            var tasks = Enumerable.Range(1, 50).Select(async userIndex =>
            {
                var handler = new ToggleSeatLockHandler(db, atomicLockService, fakeNotifier);
                return await handler.Handle(
                    new ToggleSeatLockCommand(ev.Id, targetSeat.Id, $"auth0|buyer_{userIndex}", Lock: true),
                    CancellationToken.None);
            });

            var results = await Task.WhenAll(tasks);

            // Assert: Strictly 1 user acquires the lock; 49 are rejected cleanly
            Assert.Equal(1, results.Count(r => r));
            Assert.Equal(49, results.Count(r => !r));
        }

        [Fact]
        public void QrCodePayload_TamperedSignature_IsRejected()
        {
            // Arrange
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Security:QrSigningSecret"] = "UnitTest-Secret-Key-12345!" })
                .Build();
            var generator = new TicketGeneratorService(config);

            var ticketId = Guid.NewGuid();
            var eventId = Guid.NewGuid();
            var validPayload = generator.GenerateSignedQrPayload(ticketId, eventId);

            // Act: Tamper with one character in the HMAC signature
            var tamperedPayload = validPayload[..^1] + (validPayload[^1] == 'A' ? 'B' : 'A');

            // Assert
            Assert.True(generator.VerifyQrPayload(validPayload, out var parsedTicketId, out var parsedEventId));
            Assert.Equal(ticketId, parsedTicketId);
            Assert.Equal(eventId, parsedEventId);
            Assert.False(generator.VerifyQrPayload(tamperedPayload, out _, out _));
        }

        // Thread-safe simulation of Redis SET NX semantics
        private sealed class ThreadSafeInMemorySeatLockService : ISeatLockService
        {
            private readonly ConcurrentDictionary<string, string> _locks = new();

            public Task<bool> TryLockSeatAsync(Guid eventId, Guid seatId, string userId, TimeSpan ttl) =>
                Task.FromResult(_locks.TryAdd($"{eventId}:{seatId}", userId));

            public Task<bool> ReleaseSeatLockAsync(Guid eventId, Guid seatId, string userId) =>
                Task.FromResult(_locks.TryRemove($"{eventId}:{seatId}", out _));

            public Task<Dictionary<Guid, string>> GetActiveLocksForEventAsync(Guid eventId) =>
                Task.FromResult(new Dictionary<Guid, string>());
        }

        private sealed class NoOpSeatNotifier : ISeatNotificationService
        {
            public Task NotifySeatStatusChangedAsync(Guid eventId, Guid seatId, string status, string? lockedByUserId) =>
                Task.CompletedTask;
        }
    }

}
