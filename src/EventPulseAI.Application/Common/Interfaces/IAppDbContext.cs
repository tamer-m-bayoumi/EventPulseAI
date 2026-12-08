using EventPulseAI.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface IAppDbContext
    {
        DbSet<Organizer> Organizers { get; }
        DbSet<Venue> Venues { get; }
        DbSet<Event> Events { get; }
        DbSet<Seat> Seats { get; }
        DbSet<Booking> Bookings { get; }
        DbSet<Ticket> Tickets { get; }
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
