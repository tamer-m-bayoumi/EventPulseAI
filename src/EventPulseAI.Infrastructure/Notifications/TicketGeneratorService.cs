using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Entities;
using Microsoft.Extensions.Configuration;
using QRCoder;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Infrastructure.Notifications
{
    public class TicketGeneratorService : ITicketGeneratorService
    {
        private static readonly Lazy<string> TicketFontFamily = new(RegisterArabicFont);
        private readonly byte[] _hmacSecret;

        public TicketGeneratorService(IConfiguration configuration)
        {
            // Configure QuestPDF Community License (Free for personal/portfolio & <$1M revenue)
            QuestPDF.Settings.License = LicenseType.Community;

            var secret = configuration["Security:QrSigningSecret"]
                ?? "EventPulse-Default-Fallback-Secret-2026!";
            _hmacSecret = Encoding.UTF8.GetBytes(secret);
        }

        public string GenerateSignedQrPayload(Guid ticketId, Guid eventId)
        {
            var rawData = $"{ticketId}:{eventId}";
            using var hmac = new HMACSHA256(_hmacSecret);
            var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(rawData)))[..16];
            return $"{rawData}:{signature}";
        }

        public bool VerifyQrPayload(string payload, out Guid ticketId, out Guid eventId)
        {
            ticketId = Guid.Empty;
            eventId = Guid.Empty;

            var parts = payload.Split(':');
            if (parts.Length != 3 || !Guid.TryParse(parts[0], out ticketId) || !Guid.TryParse(parts[1], out eventId))
                return false;

            var expectedPayload = GenerateSignedQrPayload(ticketId, eventId);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(payload),
                Encoding.UTF8.GetBytes(expectedPayload));
        }

        private static string RegisterArabicFont()
        {
            var fontDirectory = OperatingSystem.IsWindows()
                ? Environment.GetFolderPath(Environment.SpecialFolder.Fonts)
                : "/usr/share/fonts";
            if (!Directory.Exists(fontDirectory))
                return OperatingSystem.IsWindows() ? "Arial" : "Lato";

            var fontFiles = Directory.EnumerateFiles(fontDirectory, "*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
                               path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var family = OperatingSystem.IsWindows() ? "Arial" : "DejaVu Sans";
            var arabicFontFiles = OperatingSystem.IsWindows()
                ? fontFiles.Where(path => Path.GetFileName(path).StartsWith("arial", StringComparison.OrdinalIgnoreCase)).ToList()
                : fontFiles.Where(path => Path.GetFileName(path).StartsWith("DejaVuSans", StringComparison.OrdinalIgnoreCase)).ToList();

            if (arabicFontFiles.Count == 0 && !OperatingSystem.IsWindows())
            {
                arabicFontFiles = fontFiles
                    .Where(path => Path.GetFileName(path).Contains("arabic", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                family = "Noto Sans Arabic";
            }

            foreach (var fontFile in arabicFontFiles)
            {
                using var stream = File.OpenRead(fontFile);
                FontManager.RegisterFont(stream);
            }

            return arabicFontFiles.Count > 0 ? family : OperatingSystem.IsWindows() ? "Arial" : "Lato";
        }

        public byte[] GenerateTicketPdf(Ticket ticket, Event ev, Seat seat, Booking booking)
        {
            // 1. Render PNG QR Code bytes using QRCoder
            using var qrGenerator = new QRCodeGenerator();
            using var qrData = qrGenerator.CreateQrCode(ticket.QrCodePayload, QRCodeGenerator.ECCLevel.Q);
            using var qrCode = new PngByteQRCode(qrData);
            byte[] qrPngBytes = qrCode.GetGraphic(10);

            // 2. Render Ticket PDF using QuestPDF
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A5.Landscape());
                    page.Margin(20);
                    page.DefaultTextStyle(x => x.FontFamily(TicketFontFamily.Value).FontSize(11));

                    page.Content().Border(2).BorderColor(Colors.Indigo.Darken3).Padding(20).Row(row =>
                    {
                        row.RelativeItem(3).Column(col =>
                        {
                            col.Item().Text("EVENTPULSE AI • OFFICIAL E-TICKET")
                                .FontSize(10).Bold().FontColor(Colors.Indigo.Medium);

                            col.Item().PaddingTop(6).Text(ev.Title)
                                .FontSize(20).Bold().FontColor(Colors.Indigo.Darken4);

                            col.Item().PaddingTop(10).Text($"Venue: {ev.Venue.Name}, {ev.Venue.City}");
                            col.Item().Text($"Date: {ev.StartTimeUtc.ToLocalTime():f}");
                            col.Item().PaddingTop(10).Text($"Attendee: {booking.AttendeeName}").Bold();

                            col.Item().PaddingTop(12).Background(Colors.Grey.Lighten4).Padding(10).Row(seatRow =>
                            {
                                seatRow.RelativeItem().Text($"SECTION: {seat.Section}").Bold();
                                seatRow.RelativeItem().Text($"ROW: {seat.Row}").Bold();
                                seatRow.RelativeItem().Text($"SEAT: {seat.Number}").Bold();
                            });

                            col.Item().PaddingTop(10).Text($"Ticket ID: {ticket.Id}")
                                .FontSize(8).FontColor(Colors.Grey.Darken1);
                        });

                        row.RelativeItem(1).AlignCenter().AlignMiddle().Column(qrCol =>
                        {
                            qrCol.Item().Image(qrPngBytes);
                            qrCol.Item().AlignCenter().PaddingTop(4).Text("Scan at Gate").FontSize(9).Bold();
                        });
                    });
                });
            }).GeneratePdf();
        }
    }
}
