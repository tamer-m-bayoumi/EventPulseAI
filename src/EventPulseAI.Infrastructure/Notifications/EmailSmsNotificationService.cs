using EventPulseAI.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Resend;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Twilio;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;

namespace EventPulseAI.Infrastructure.Notifications
{
    public class EmailSmsNotificationService : INotificationService
    {
        private readonly IResend _resend;
        private readonly string? _twilioSid;
        private readonly string? _twilioToken;
        private readonly string? _twilioFrom;
        private readonly ILogger<EmailSmsNotificationService> _logger;

        public EmailSmsNotificationService(IConfiguration config, ILogger<EmailSmsNotificationService> logger)
        {
            _logger = logger;
            var resendKey = config["Resend:ApiKey"] ?? "re_placeholder";
            _resend = ResendClient.Create(resendKey);

            _twilioSid = config["Twilio:AccountSid"];
            _twilioToken = config["Twilio:AuthToken"];
            _twilioFrom = config["Twilio:FromPhoneNumber"];
        }

        public async Task SendTicketEmailAsync(string toEmail, string attendeeName, string eventTitle, byte[] pdfBytes, string fileName)
        {
            try
            {
                var message = new EmailMessage
                {
                    From = "EventPulse AI <onboarding@resend.dev>", // Resend free sandbox sender
                    To = toEmail,
                    Subject = $"Your E-Ticket for {eventTitle}",
                    HtmlBody = $"<h2>Hi {attendeeName},</h2><p>Your booking for <strong>{eventTitle}</strong> is confirmed! Your QR e-ticket is attached as a PDF.</p>",
                    Attachments =
                    [
                        new EmailAttachment
                        {
                            Filename = fileName,
                            Content = pdfBytes
                        }
                    ]
                };

                await _resend.EmailSendAsync(message);
            }
            catch (Exception ex)
            {
                // Log without crashing webhook fulfillment (on Resend free tier, only registered email receives mail)
                _logger.LogWarning(ex, "Resend email delivery skipped or failed for {Email}", toEmail);
            }
        }

        public async Task SendBookingSmsAsync(string? phoneNumber, string attendeeName, string eventTitle, int ticketCount)
        {
            if (string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(_twilioSid))
            {
                _logger.LogWarning("SMS skipped: PhoneNumber='{Phone}', HasTwilioSid={HasSid}",
                    phoneNumber, !string.IsNullOrWhiteSpace(_twilioSid));
                return;
            }

            try
            {
                TwilioClient.Init(_twilioSid, _twilioToken);

                var msg = await MessageResource.CreateAsync(
                     to: new PhoneNumber($"whatsapp:{phoneNumber.Trim()}"),
                     from: new PhoneNumber($"whatsapp:{_twilioFrom!.Trim()}"),
                     body: $"EventPulse AI: Hi {attendeeName}! Your {ticketCount} ticket(s) for {eventTitle} are confirmed.");

                //var msg = await MessageResource.CreateAsync(
                //    to: new PhoneNumber(phoneNumber.Trim()),
                //    from: new PhoneNumber(_twilioFrom),
                //    body: $"EventPulse AI: Hi {attendeeName}! Your {ticketCount} ticket(s) for {eventTitle} are confirmed.");

                _logger.LogInformation("Twilio SMS sent! SID: {Sid}, Status: {Status}", msg.Sid, msg.Status);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Twilio SMS failed for {Phone}: {Message}", phoneNumber, ex.Message);
            }
        }
    }
}
