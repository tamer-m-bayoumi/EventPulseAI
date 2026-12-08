using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Entities;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Features.Venues
{
    public record CreateVenueCommand(
    string Auth0UserId,
    string OrganizerEmail,
    string Name,
    string Address,
    string City,
    string Country,
    int TotalCapacity) : IRequest<Guid>;

    public class CreateVenueValidator : AbstractValidator<CreateVenueCommand>
    {
        public CreateVenueValidator()
        {
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
            RuleFor(x => x.City).NotEmpty().MaximumLength(100);
            RuleFor(x => x.TotalCapacity).GreaterThan(0).LessThanOrEqualTo(50000);
        }
    }

    public class CreateVenueHandler(IAppDbContext db) : IRequestHandler<CreateVenueCommand, Guid>
    {
        public async Task<Guid> Handle(CreateVenueCommand request, CancellationToken cancellationToken)
        {
            // Auto-provision Organizer profile on first action if it doesn't exist yet
            var organizer = await db.Organizers
                .FirstOrDefaultAsync(o => o.Auth0UserId == request.Auth0UserId, cancellationToken);

            if (organizer is null)
            {
                organizer = new Organizer
                {
                    Auth0UserId = request.Auth0UserId,
                    BusinessName = $"{request.OrganizerEmail.Split('@')[0]} Events",
                    ContactEmail = request.OrganizerEmail,
                    IsVerified = true
                };
                db.Organizers.Add(organizer);
            }

            var venue = new Venue
            {
                OrganizerId = organizer.Id,
                Name = request.Name,
                Address = request.Address,
                City = request.City,
                Country = request.Country,
                TotalCapacity = request.TotalCapacity
            };

            db.Venues.Add(venue);
            await db.SaveChangesAsync(cancellationToken);
            return venue.Id;
        }
    }
}
