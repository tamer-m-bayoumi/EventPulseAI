using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pgvector;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace EventPulseAI.Infrastructure.Persistence
{
    public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
    {
        public DbSet<Organizer> Organizers => Set<Organizer>();
        public DbSet<Venue> Venues => Set<Venue>();
        public DbSet<Event> Events => Set<Event>();
        public DbSet<Seat> Seats => Set<Seat>();
        public DbSet<Booking> Bookings => Set<Booking>();
        public DbSet<Ticket> Tickets => Set<Ticket>();
        public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            bool isNpgsql = Database.IsNpgsql();

            if (isNpgsql)
            {
                // Enable pgvector extension in Neon PostgreSQL
                modelBuilder.HasPostgresExtension("vector");
            }

            // Organizer Configuration
            modelBuilder.Entity<Organizer>(entity =>
            {
                entity.HasKey(o => o.Id);
                entity.HasIndex(o => o.Auth0UserId).IsUnique();
                entity.Property(o => o.BusinessName).HasMaxLength(200).IsRequired();
                entity.Property(o => o.ContactEmail).HasMaxLength(200).IsRequired();
            });

            // Venue Configuration (with JSONB seat layout on PostgreSQL)
            modelBuilder.Entity<Venue>(entity =>
            {
                entity.HasKey(v => v.Id);
                entity.Property(v => v.Name).HasMaxLength(200).IsRequired();

                if (isNpgsql)
                {
                    entity.Property(v => v.SeatLayoutJson).HasColumnType("jsonb");
                }

                entity.HasOne(v => v.Organizer)
                      .WithMany(o => o.Venues)
                      .HasForeignKey(v => v.OrganizerId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // Event Configuration (with 768-dim Gemini Vector Embedding)
            modelBuilder.Entity<Event>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Title).HasMaxLength(250).IsRequired();
                entity.Property(e => e.Category).HasMaxLength(100).IsRequired();

                if (isNpgsql)
                {
                    entity.Property(e => e.SearchEmbedding).HasColumnType("vector(768)");

                    // HNSW index for fast semantic vector search in PostgreSQL
                    entity.HasIndex(e => e.SearchEmbedding)
                          .HasMethod("hnsw")
                          .HasOperators("vector_cosine_ops");
                }
                else
                {
                    // Convert Vector directly to a JSON string for EF Core 9 InMemory tests
                    var vectorConverter = new ValueConverter<Vector?, string?>(
                        v => v == null ? null : JsonSerializer.Serialize(v.ToArray(), (JsonSerializerOptions?)null),
                        v => v == null ? null : new Vector(JsonSerializer.Deserialize<float[]>(v, (JsonSerializerOptions?)null)!));

                    entity.Property(e => e.SearchEmbedding)
                          .HasConversion(vectorConverter);
                }

                entity.HasOne(e => e.Organizer)
                      .WithMany(o => o.Events)
                      .HasForeignKey(e => e.OrganizerId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.Venue)
                      .WithMany(v => v.Events)
                      .HasForeignKey(e => e.VenueId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(e => new { e.Status, e.StartTimeUtc });
                entity.HasIndex(e => new { e.Status, e.Category, e.StartTimeUtc });
            });

            // Seat Configuration (with PostgreSQL xmin Concurrency Token)
            modelBuilder.Entity<Seat>(entity =>
            {
                entity.HasKey(s => s.Id);
                entity.Property(s => s.Price).HasPrecision(18, 2);
                entity.Property(s => s.Currency).HasMaxLength(3);

                if (isNpgsql)
                {
                    // Maps to PostgreSQL system column 'xmin'
                    entity.Property(s => s.RowVersion).IsRowVersion();
                }

                // Prevent duplicate seat labels within the same event
                entity.HasIndex(s => new { s.EventId, s.Section, s.Row, s.Number }).IsUnique();

                entity.HasOne(s => s.Event)
                      .WithMany(e => e.Seats)
                      .HasForeignKey(s => s.EventId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(s => new { s.EventId, s.Status });
            });

            // Booking Configuration
            modelBuilder.Entity<Booking>(entity =>
            {
                entity.HasKey(b => b.Id);
                entity.Property(b => b.TotalAmount).HasPrecision(18, 2);
                entity.Property(b => b.PlatformFeeAmount).HasPrecision(18, 2);
                entity.HasIndex(b => b.PaymentIntentId);
                entity.HasIndex(b => b.AttendeeAuth0Id);
                entity.HasIndex(b => new { b.AttendeeAuth0Id, b.Status, b.CreatedAtUtc });

                entity.HasOne(b => b.Event)
                      .WithMany(e => e.Bookings)
                      .HasForeignKey(b => b.EventId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // Ticket Configuration
            modelBuilder.Entity<Ticket>(entity =>
            {
                entity.HasKey(t => t.Id);
                entity.HasIndex(t => t.QrCodePayload).IsUnique();

                entity.HasOne(t => t.Booking)
                      .WithMany(b => b.Tickets)
                      .HasForeignKey(t => t.BookingId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(t => t.Seat)
                      .WithMany()
                      .HasForeignKey(t => t.SeatId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<OutboxMessage>(entity =>
            {
                entity.HasKey(m => m.Id);
                entity.Property(m => m.MessageType).HasMaxLength(100).IsRequired();
                entity.Property(m => m.Payload).IsRequired();
                entity.HasIndex(m => new { m.Status, m.NextAttemptUtc });
            });
        }
    }
}
