using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.Bookings;
using EventPulseAI.Domain.Entities;
using EventPulseAI.Domain.Enums;
using EventPulseAI.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;


namespace EventPulseAI.IntegrationTests
{
    public class BookingReconciliationTests
    {
        private static AppDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: $"EventPulseReconcileTest_{Guid.NewGuid()}")
                .Options;
            return new AppDbContext(options);
        }

        [Fact]
        public async Task GetMyTickets_WhenGatewayReportsPaid_DispatchesFulfillBookingAndIncrementsCount()
        {
            // Arrange
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Coca-Cola Arena", City = "Dubai", TotalCapacity = 100 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "AI Summit", Category = "Tech" };
            var seat = new Seat { EventId = ev.Id, Section = "VIP", Row = "A", Number = "1", Price = 250m, Status = SeatStatus.Available };

            var pendingBooking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                AttendeeName = "Tamer",
                AttendeeEmail = "tamer@test.com",
                TotalAmount = 250m,
                PaymentProvider = "Stripe",
                PaymentIntentId = "cs_test_delayed_webhook_123",
                Status = BookingStatus.PendingPayment,
                CreatedAtUtc = DateTime.UtcNow.AddMinutes(-2)
            };
            pendingBooking.Tickets.Add(new Ticket { BookingId = pendingBooking.Id, EventId = ev.Id, SeatId = seat.Id, QrCodePayload = "PENDING" });

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(seat);
            db.Bookings.Add(pendingBooking);
            await db.SaveChangesAsync();

            var fakeGateway = new ConfigurablePaymentGateway(isPaid: true, transactionId: "pi_settled_999", checkoutUrl: null);
            var spyMediator = new SpyMediator();
            var handler = new GetMyTicketsWithReconciliationHandler(
                db,
                new SingleGatewayFactory(fakeGateway),
                new StubSeatLockService(),
                spyMediator);

            // Act
            var result = await handler.Handle(new GetMyTicketsWithReconciliationQuery("auth0|buyer1"), CancellationToken.None);

            // Assert: Active reconciliation triggered FulfillBookingCommand with settled transaction ID
            Assert.Equal(1, result.AutoReconciledCount);
            var fulfillCmd = Assert.Single(spyMediator.SentCommands.OfType<FulfillBookingCommand>());
            Assert.Equal(pendingBooking.Id, fulfillCmd.BookingId);
            Assert.Equal("pi_settled_999", fulfillCmd.ExternalTransactionId);
        }

        [Fact]
        public async Task GetMyTickets_ExpiresOldPendingBookings_AndReturnsActiveCheckoutUrl()
        {
            // Arrange
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Dubai Opera", City = "Dubai", TotalCapacity = 100 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Jazz Night", Category = "Music" };
            var seat1 = new Seat { EventId = ev.Id, Section = "Standard", Row = "B", Number = "1", Price = 100m, Status = SeatStatus.Available };
            var seat2 = new Seat { EventId = ev.Id, Section = "Standard", Row = "B", Number = "2", Price = 100m, Status = SeatStatus.Available };

            // Booking 1: Created 3 mins ago (Still within 10-min hold window)
            var recentBooking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                TotalAmount = 100m,
                Currency = "AED",
                PaymentProvider = "Stripe",
                PaymentIntentId = "cs_test_active_456",
                Status = BookingStatus.PendingPayment,
                CreatedAtUtc = DateTime.UtcNow.AddMinutes(-3)
            };
            recentBooking.Tickets.Add(new Ticket { BookingId = recentBooking.Id, EventId = ev.Id, SeatId = seat1.Id, QrCodePayload = "PENDING-1" });

            // Booking 2: Created 20 mins ago (Abandoned > 15 mins, should auto-cancel)
            var abandonedBooking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                TotalAmount = 100m,
                Currency = "AED",
                PaymentProvider = "Stripe",
                PaymentIntentId = "cs_test_expired_789",
                Status = BookingStatus.PendingPayment,
                CreatedAtUtc = DateTime.UtcNow.AddMinutes(-20)
            };
            abandonedBooking.Tickets.Add(new Ticket { BookingId = abandonedBooking.Id, EventId = ev.Id, SeatId = seat2.Id, QrCodePayload = "PENDING-2" });

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.AddRange(seat1, seat2);
            db.Bookings.AddRange(recentBooking, abandonedBooking);
            await db.SaveChangesAsync();

            var fakeGateway = new ConfigurablePaymentGateway(isPaid: false, transactionId: null, checkoutUrl: "https://stripe.com");
            var lockService = new StubSeatLockService(new Dictionary<Guid, string> { [seat1.Id] = "auth0|buyer1" });

            var handler = new GetMyTicketsWithReconciliationHandler(
                db,
                new SingleGatewayFactory(fakeGateway),
                lockService,
                new SpyMediator());

            // Act
            var result = await handler.Handle(new GetMyTicketsWithReconciliationQuery("auth0|buyer1"), CancellationToken.None);

            // Assert: Abandoned booking is Cancelled in DB; recent booking remains active with CheckoutUrl
            var dbAbandoned = await db.Bookings.FirstAsync(b => b.Id == abandonedBooking.Id);
            Assert.Equal(BookingStatus.Cancelled, dbAbandoned.Status);

            var activeDto = Assert.Single(result.PendingBookings);
            Assert.Equal(recentBooking.Id, activeDto.BookingId);
            Assert.True(activeDto.IsSeatHoldStillActive);
            Assert.Equal("https://stripe.com", activeDto.CheckoutUrl);
        }

        [Fact]
        public async Task CancelPendingBooking_CancelsBooking_ReleasesRedisLock_AndNotifiesSignalR()
        {
            // Arrange
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Arena", City = "Dubai", TotalCapacity = 50 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Comedy Show", Category = "Comedy" };
            var seat = new Seat { EventId = ev.Id, Section = "VIP", Row = "A", Number = "2", Price = 200m, Status = SeatStatus.Available };

            var booking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                Status = BookingStatus.PendingPayment
            };
            booking.Tickets.Add(new Ticket { BookingId = booking.Id, EventId = ev.Id, SeatId = seat.Id, QrCodePayload = "PENDING" });

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(seat);
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();

            var lockService = new StubSeatLockService(new Dictionary<Guid, string> { [seat.Id] = "auth0|buyer1" });
            var spyNotifier = new SpySeatNotifier();
            var handler = new CancelPendingBookingHandler(db, lockService, spyNotifier);

            // Act
            var cancelled = await handler.Handle(new CancelPendingBookingCommand(booking.Id, "auth0|buyer1"), CancellationToken.None);

            // Assert
            Assert.True(cancelled);
            var updatedBooking = await db.Bookings.FirstAsync(b => b.Id == booking.Id);
            Assert.Equal(BookingStatus.Cancelled, updatedBooking.Status);
            Assert.Contains(seat.Id, lockService.ReleasedSeatIds);
            Assert.Contains(spyNotifier.Notifications, n => n.SeatId == seat.Id && n.Status == "Available");
        }

        // --- Test Doubles ---

        private sealed class ConfigurablePaymentGateway(bool isPaid, string? transactionId, string? checkoutUrl) : IPaymentGateway
        {
            public string ProviderName => "Stripe";

            public Task<CheckoutSessionCreationResult> CreateCheckoutSessionAsync(
                Guid bookingId, string eventTitle, string customerEmail, List<CheckoutLineItem> items,
                string successUrl, string cancelUrl, CancellationToken cancellationToken = default) =>
                Task.FromResult(new CheckoutSessionCreationResult("https://checkout.test", "cs_test"));

            public Task<PaymentVerificationResult> VerifyCheckoutSessionAsync(string externalSessionId, CancellationToken cancellationToken = default) =>
                Task.FromResult(new PaymentVerificationResult(isPaid, transactionId, checkoutUrl));

            public Task RefundPaymentAsync(string externalTransactionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

            public PaymentWebhookResult ParseWebhook(string rawBody, IDictionary<string, string> headers) => new(WebhookAction.Ignore, null, null);
        }

        private sealed class SingleGatewayFactory(IPaymentGateway gateway) : IPaymentGatewayFactory
        {
            public IPaymentGateway GetDefaultGateway() => gateway;
            public IPaymentGateway GetGateway(string providerName) => gateway;
        }

        private sealed class StubSeatLockService(Dictionary<Guid, string>? initialLocks = null) : ISeatLockService
        {
            private readonly Dictionary<Guid, string> _locks = initialLocks ?? new();

            public List<Guid> ReleasedSeatIds { get; } = new();

            public Task<bool> TryLockSeatAsync(Guid eventId, Guid seatId, string userId, TimeSpan ttl) =>
                Task.FromResult(true);

            public Task<bool> ReleaseSeatLockAsync(Guid eventId, Guid seatId, string userId)
            {
                if (_locks.TryGetValue(seatId, out var owner) && owner == userId)
                {
                    _locks.Remove(seatId);
                    ReleasedSeatIds.Add(seatId);
                    return Task.FromResult(true);
                }

                return Task.FromResult(false);
            }

            public Task<Dictionary<Guid, string>> GetActiveLocksForEventAsync(Guid eventId) =>
                Task.FromResult(_locks);
        }

        private sealed class SpySeatNotifier : ISeatNotificationService
        {
            public List<(Guid EventId, Guid SeatId, string Status)> Notifications { get; } = new();

            public Task NotifySeatStatusChangedAsync(
                Guid eventId,
                Guid seatId,
                string status,
                string? lockedByUserId)
            {
                Notifications.Add((eventId, seatId, status));
                return Task.CompletedTask;
            }
        }

        private sealed class SpyMediator : IMediator
        {
            public List<object> SentCommands { get; } = new();

            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default)
            {
                SentCommands.Add(request);
                return Task.FromResult(default(TResponse)!);
            }

            public Task Send<TRequest>(
                TRequest request,
                CancellationToken cancellationToken = default)
                where TRequest : IRequest
            {
                SentCommands.Add(request);
                return Task.CompletedTask;
            }

            public Task<object?> Send(
                object request,
                CancellationToken cancellationToken = default)
            {
                SentCommands.Add(request);
                return Task.FromResult<object?>(null);
            }

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotImplementedException();

            public IAsyncEnumerable<object?> CreateStream(
                object request,
                CancellationToken cancellationToken = default) =>
                throw new NotImplementedException();

            public Task Publish(
                object notification,
                CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public Task Publish<TNotification>(
                TNotification notification,
                CancellationToken cancellationToken = default)
                where TNotification : INotification =>
                Task.CompletedTask;
        }
    }
}
