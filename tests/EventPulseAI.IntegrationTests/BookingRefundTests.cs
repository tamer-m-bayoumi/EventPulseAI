using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.Bookings;
using EventPulseAI.Domain.Entities;
using EventPulseAI.Domain.Enums;
using EventPulseAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.IntegrationTests
{
    public class BookingRefundTests
    {
        private static AppDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: $"EventPulseRefundTest_{Guid.NewGuid()}")
                .Options;
            return new AppDbContext(options);
        }

        [Fact]
        public async Task RefundBooking_ValidConfirmedBooking_CallsOriginalPaymentGateway()
        {
            // Arrange
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Coca-Cola Arena", City = "Dubai", TotalCapacity = 100 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Tech Summit", Category = "Conference" };
            var seat = new Seat { EventId = ev.Id, Section = "VIP", Row = "A", Number = "1", Price = 300m, Status = SeatStatus.Sold };
            var booking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                AttendeeName = "Ali",
                AttendeeEmail = "ali@test.com",
                TotalAmount = 300m,
                PaymentProvider = "Stripe",
                PaymentIntentId = "pi_test_12345",
                Status = BookingStatus.Confirmed
            };
            var ticket = new Ticket { BookingId = booking.Id, EventId = ev.Id, SeatId = seat.Id, QrCodePayload = "QR-123", Status = TicketStatus.Valid };

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(seat);
            db.Bookings.Add(booking);
            db.Tickets.Add(ticket);
            await db.SaveChangesAsync();

            var fakeGateway = new FakePaymentGateway("Stripe");
            var factory = new FakePaymentGatewayFactory(fakeGateway);
            var handler = new RefundBookingHandler(db, factory);

            // Act
            var result = await handler.Handle(new RefundBookingCommand(booking.Id, "auth0|org1"), CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Single(fakeGateway.RefundedTransactionIds);
            Assert.Equal("pi_test_12345", fakeGateway.RefundedTransactionIds[0]);
        }

        [Fact]
        public async Task RefundBooking_WhenTicketAlreadyCheckedIn_ThrowsInvalidOperationException()
        {
            // Arrange
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Dubai Opera", City = "Dubai", TotalCapacity = 100 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Symphony Night", Category = "Music" };
            var seat = new Seat { EventId = ev.Id, Section = "VIP", Row = "B", Number = "5", Price = 400m, Status = SeatStatus.Sold };
            var booking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                PaymentProvider = "Stripe",
                PaymentIntentId = "pi_test_99999",
                Status = BookingStatus.Confirmed
            };
            var scannedTicket = new Ticket
            {
                BookingId = booking.Id,
                EventId = ev.Id,
                SeatId = seat.Id,
                QrCodePayload = "QR-SCANNED",
                Status = TicketStatus.CheckedIn,
                CheckedInAtUtc = DateTime.UtcNow
            };

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(seat);
            db.Bookings.Add(booking);
            db.Tickets.Add(scannedTicket);
            await db.SaveChangesAsync();

            var fakeGateway = new FakePaymentGateway("Stripe");
            var handler = new RefundBookingHandler(db, new FakePaymentGatewayFactory(fakeGateway));

            // Act & Assert: Gate-scanned tickets cannot be refunded
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new RefundBookingCommand(booking.Id, "auth0|org1"), CancellationToken.None));

            Assert.Empty(fakeGateway.RefundedTransactionIds);
        }

        [Fact]
        public async Task ProcessChargeRefunded_RevokesTickets_ReopensSeats_AndBroadcastsSignalR()
        {
            // Arrange
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Arena", City = "Dubai", TotalCapacity = 50 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Live Show", Category = "Music" };
            var seat = new Seat { EventId = ev.Id, Section = "Standard", Row = "C", Number = "3", Price = 150m, Status = SeatStatus.Sold };
            var booking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|buyer1",
                PaymentProvider = "Stripe",
                PaymentIntentId = "pi_refund_webhook_777",
                Status = BookingStatus.Confirmed
            };
            var ticket = new Ticket { BookingId = booking.Id, EventId = ev.Id, SeatId = seat.Id, QrCodePayload = "QR-777", Status = TicketStatus.Valid };

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(seat);
            db.Bookings.Add(booking);
            db.Tickets.Add(ticket);
            await db.SaveChangesAsync();

            var spyNotifier = new SpySeatNotifier();
            var handler = new ProcessChargeRefundedHandler(db, spyNotifier);

            // Act
            await handler.Handle(new ProcessChargeRefundedCommand("pi_refund_webhook_777"), CancellationToken.None);

            // Assert: Booking is Refunded, Ticket is Revoked, Seat is Available again, and SignalR broadcasted
            var updatedBooking = await db.Bookings.Include(b => b.Tickets).ThenInclude(t => t.Seat).FirstAsync(b => b.Id == booking.Id);
            Assert.Equal(BookingStatus.Refunded, updatedBooking.Status);
            Assert.All(updatedBooking.Tickets, t =>
            {
                Assert.Equal(TicketStatus.Revoked, t.Status);
                Assert.Equal(SeatStatus.Available, t.Seat.Status);
            });
            Assert.Contains(spyNotifier.Notifications, n => n.SeatId == seat.Id && n.Status == "Available");
        }

        [Fact]
        public async Task FulfillBooking_WhenSeatAlreadySoldMidCheckout_TriggersCompensatingRefund()
        {
            // Arrange: Seat was already sold to another buyer while this user took >10 mins on Stripe
            await using var db = CreateInMemoryDb();
            var organizer = new Organizer { Auth0UserId = "auth0|org1", BusinessName = "Dubai Events", ContactEmail = "org@test.com" };
            var venue = new Venue { OrganizerId = organizer.Id, Name = "Arena", City = "Dubai", TotalCapacity = 50 };
            var ev = new Event { OrganizerId = organizer.Id, VenueId = venue.Id, Title = "Sold Out Show", Category = "Music" };
            var alreadySoldSeat = new Seat { EventId = ev.Id, Section = "VIP", Row = "A", Number = "1", Price = 500m, Status = SeatStatus.Sold };
            var lateBooking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = "auth0|late_buyer",
                AttendeeName = "Late Buyer",
                AttendeeEmail = "late@test.com",
                PaymentProvider = "Stripe",
                Status = BookingStatus.PendingPayment
            };
            lateBooking.Tickets.Add(new Ticket { BookingId = lateBooking.Id, EventId = ev.Id, SeatId = alreadySoldSeat.Id, QrCodePayload = "PENDING" });

            db.Organizers.Add(organizer);
            db.Venues.Add(venue);
            db.Events.Add(ev);
            db.Seats.Add(alreadySoldSeat);
            db.Bookings.Add(lateBooking);
            await db.SaveChangesAsync();

            var fakeGateway = new FakePaymentGateway("Stripe");
            var handler = new FulfillBookingHandler(
                db,
                new NoOpSeatLockService(),
                new SpySeatNotifier(),
                new StubTicketGenerator(),
                new FakePaymentGatewayFactory(fakeGateway),
                NullLogger<FulfillBookingHandler>.Instance);

            // Act
            await handler.Handle(new FulfillBookingCommand(lateBooking.Id, "pi_late_payment_888"), CancellationToken.None);

            // Assert: Booking is automatically marked Refunded and Stripe RefundPaymentAsync was called
            var finalBooking = await db.Bookings.FirstAsync(b => b.Id == lateBooking.Id);
            Assert.Equal(BookingStatus.Refunded, finalBooking.Status);
            Assert.Contains("pi_late_payment_888", fakeGateway.RefundedTransactionIds);
        }

        // --- Test Doubles (Fakes & Spies) ---

        private sealed class FakePaymentGateway(string providerName) : IPaymentGateway
        {
            public string ProviderName { get; } = providerName;
            public List<string> RefundedTransactionIds { get; } = new();

            public Task<CheckoutSessionCreationResult> CreateCheckoutSessionAsync(
                Guid bookingId, string eventTitle, string customerEmail, List<CheckoutLineItem> items,
                string successUrl, string cancelUrl, CancellationToken cancellationToken = default) =>
                Task.FromResult(new CheckoutSessionCreationResult("https://checkout.test", "cs_test_1"));

            public Task<PaymentVerificationResult> VerifyCheckoutSessionAsync(string externalSessionId, CancellationToken cancellationToken = default) =>
                Task.FromResult(new PaymentVerificationResult(false, null, null));

            public Task RefundPaymentAsync(string externalTransactionId, CancellationToken cancellationToken = default)
            {
                RefundedTransactionIds.Add(externalTransactionId);
                return Task.CompletedTask;
            }
            public PaymentWebhookResult ParseWebhook(string rawBody, IDictionary<string, string> headers) =>
            new(WebhookAction.Ignore, null, null);
        }
        private sealed class FakePaymentGatewayFactory(IPaymentGateway gateway) : IPaymentGatewayFactory
        {
            public IPaymentGateway GetDefaultGateway() => gateway;
            public IPaymentGateway GetGateway(string providerName) => gateway;
        }
        private sealed class SpySeatNotifier : ISeatNotificationService
        {
            public List<(Guid EventId, Guid SeatId, string Status)> Notifications { get; } = new();
            public Task NotifySeatStatusChangedAsync(Guid eventId, Guid seatId, string status, string? lockedByUserId)
            {
                Notifications.Add((eventId, seatId, status));
                return Task.CompletedTask;
            }
        }
        private sealed class NoOpSeatLockService : ISeatLockService
        {
            public Task<bool> TryLockSeatAsync(Guid eventId, Guid seatId, string userId, TimeSpan ttl) => Task.FromResult(true);
            public Task<bool> ReleaseSeatLockAsync(Guid eventId, Guid seatId, string userId) => Task.FromResult(true);
            public Task<Dictionary<Guid, string>> GetActiveLocksForEventAsync(Guid eventId) => Task.FromResult(new Dictionary<Guid, string>());
        }
        private sealed class StubTicketGenerator : ITicketGeneratorService
        {
            public string GenerateSignedQrPayload(Guid ticketId, Guid eventId) => $"{ticketId}:{eventId}:SIG";
            public bool VerifyQrPayload(string payload, out Guid ticketId, out Guid eventId) { ticketId = Guid.Empty; eventId = Guid.Empty; return true; }
            public byte[] GenerateTicketPdf(Ticket ticket, Event ev, Seat seat, Booking booking) => Array.Empty<byte>();
        }
        private sealed class NoOpNotificationService : INotificationService
        {
            public Task SendTicketEmailAsync(string toEmail, string attendeeName, string eventTitle, byte[] pdfBytes, string fileName) => Task.CompletedTask;
            public Task SendBookingSmsAsync(string? phoneNumber, string attendeeName, string eventTitle, int ticketCount) => Task.CompletedTask;
        }
    }
}
