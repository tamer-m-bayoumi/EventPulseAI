# EventPulse AI — High-Concurrency Event Ticketing & Venue SaaS

**EventPulse AI** is a cloud-native, multi-role B2B2C event ticketing and venue management platform built with **.NET 9**, **Blazor Interactive Server**, **PostgreSQL (`pgvector`)**, **Redis**, **SignalR**, and **Microsoft Semantic Kernel**.

## Key Architectural Highlights

* **Clean Architecture & CQRS:** Strictly separated `Domain`, `Application`, `Infrastructure`, `API` (Minimal APIs), and `Web` (Blazor + MudBlazor) layers using **MediatR** and **FluentValidation** pipeline behaviors.
* **Zero Double-Booking Concurrency Engine:** Uses atomic **Redis distributed locks (`SET NX EX 600`)** for 10-minute checkout seat holds paired with **ASP.NET Core SignalR** WebSockets for sub-second live seat map updates across all connected clients.
* **Hybrid AI Event Discovery & Organizer Co-Pilot:** Integrates **Microsoft Semantic Kernel** with **Google Gemini** (`gemini-embedding-001` & `gemini-3.5-flash-lite`) and **PostgreSQL `pgvector` HNSW indexes** for natural-language event search, automated marketing copy, and ticket pricing recommendations.
* **Idempotent Payment & Fulfillment Pipeline:** Integrates **Stripe Checkout** and signed webhooks (`checkout.session.completed`) to transition seats permanently to `Sold`, calculate 5% platform commissions, generate **HMAC-SHA256 signed QR PDF tickets** (`QuestPDF` + `QRCoder`), and deliver tickets via **Resend** (Email) and **Twilio** (SMS).
* **Enterprise Security & RBAC:** Powered by **Auth0** (OAuth 2.0 / OIDC) with custom role claims (`PlatformAdmin`, `Organizer`, `ScannerStaff`, `Attendee`) enforced across both Blazor routes and Minimal API authorization policies.

## Tech Stack & Cloud Integrations

| Layer | Technology |
| :--- | :--- |
| **Backend & Frontend** | .NET 9 Web API (Minimal APIs), Blazor Web App (Interactive Server), MudBlazor |
| **Database & Vector Search** | Neon Serverless PostgreSQL 17, EF Core 9, `pgvector` (768-dim cosine similarity) |
| **Distributed Locking & Realtime** | Upstash Serverless Redis, ASP.NET Core SignalR |
| **AI Orchestration** | Microsoft Semantic Kernel, Google Gemini API |
| **Payments & Fulfillment** | Stripe Checkout & Webhooks, QuestPDF, QRCoder, Resend, Twilio |
| **Identity & Media CDN** | Auth0 (OIDC + JWT RBAC), Cloudinary |
| **DevOps & Testing** | Central Package Management (`Directory.Packages.props`), xUnit, Docker Alpine, GitHub Actions |

## Getting Started

1. **Clone the repository:**
   ```bash
   git clone https://github.com
   cd EventPulseAI
   ```
2. **Configure `.NET User Secrets`** for `EventPulseAI.API` and `EventPulseAI.Web` (Postgres, Redis, Gemini, Auth0, Stripe, Cloudinary, Resend, Twilio).
3. **Apply EF Core Migrations:**
   ```bash
   dotnet ef database update --project src/EventPulseAI.Infrastructure --startup-project src/EventPulseAI.API
   ```
4. **Run Both Projects:** Set `EventPulseAI.API` and `EventPulseAI.Web` as multiple startup projects in Visual Studio 2022 and press **F5**.
