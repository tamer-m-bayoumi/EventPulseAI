using FluentValidation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Features.Events
{
    public class CreateEventValidator : AbstractValidator<CreateEventCommand>
    {
        public CreateEventValidator()
        {
            RuleFor(x => x.Title).NotEmpty().MaximumLength(250);
            RuleFor(x => x.Description).NotEmpty();
            RuleFor(x => x.StartTimeUtc).GreaterThan(DateTime.UtcNow).WithMessage("Event start time must be in the future.");
            RuleFor(x => x.EndTimeUtc).GreaterThan(x => x.StartTimeUtc).WithMessage("End time must be after start time.");
            RuleFor(x => x.BaseTicketPrice).GreaterThanOrEqualTo(0);
        }
    }
}
