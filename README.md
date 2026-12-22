# EventPulse AI — High-Concurrency Event Ticketing & Venue SaaS

**EventPulse AI** is a cloud-native, multi-role B2B2C event ticketing and venue management platform built with **.NET 9**, **Blazor Interactive Server**, **PostgreSQL (`pgvector`)**, **Redis**, **SignalR**, and **Microsoft Semantic Kernel**.

## Live Cloud Deployment (Render)

* **Web Application (Blazor + MudBlazor):** [https://onrender.com](https://onrender.com)
* **REST & SignalR API (.NET 9 Minimal APIs):** [https://onrender.com](https://onrender.com)
* **Interactive API Reference (Scalar OpenAPI):** [https://onrender.com](https://onrender.com)

*(Note: Hosted on Render's free tier—initial page load after 15 minutes of inactivity may take ~30 seconds for container cold start).*

---

## Key Architectural Highlights

* **Clean Architecture & CQRS:** Strictly separated `Domain`, `Application`, `Infrastructure`, `API` (Minimal APIs), and `Web` (Blazor + MudBlazor) layers using **MediatR** and **FluentValidation** pipeline behaviors, plus provider-agnostic EF Core value converters so integration tests run cleanly in memory.
* **Zero Double-Booking Concurrency Engine:** Uses atomic **Redis distributed locks (`SET NX EX 600`)** for 10-minute checkout seat holds paired with **ASP.NET Core SignalR** room-scoped WebSockets (`event-{eventId}`) for sub-second live seat map updates across all connected clients.
* **Hybrid AI Event Discovery & Organizer Co-Pilot:** Integrates **Microsoft Semantic Kernel** with **Google Gemini** (`gemini-embedding-001` & `gemini-3.5-flash-lite`) and **PostgreSQL `pgvector` HNSW indexes** for natural-language semantic search, automated marketing copy, and market-calibrated AED ticket pricing.
* **Decoupled Payment Gateway Strategy & Financial Resilience:**
  * **Strategy + Factory Pattern (`IPaymentGateway` & `IPaymentGatewayFactory`):** Isolates gateway SDKs, dynamic webhook signature verification (`/api/webhooks/payments/{provider}`), and refunds so regional UAE gateways (e.g., PayTabs, Tabby) can be added without modifying business handlers.
  * **Idempotent Webhooks & Active Self-Healing Reconciliation:** Verifies `checkout.session.completed` and `charge.refunded` webhooks, while `/my-tickets` actively queries the payment gateway on load to immediately fulfill delayed webhooks or expire abandoned checkouts.
  * **Compensating & Organizer UI Refunds:** Automatically issues full refunds if a seat is claimed mid-checkout after a lock expires, and lets organizers refund confirmed bookings directly from their dashboard—revoking QR passes and reopening seats via SignalR.
* **Cryptographic QR Passes & Multi-Channel Fulfillment:** Generates **HMAC-SHA256 signed QR PDF tickets** (`QuestPDF` + `QRCoder`) verified at the venue door scanner (`/scanner`) with replay/pass-back protection, delivered via **Resend** (Email) and **Twilio** (SMS/WhatsApp).
* **Enterprise Security & RBAC:** Powered by **Auth0** (OAuth 2.0 / OIDC) with custom role claims (`PlatformAdmin`, `Organizer`, `ScannerStaff`, `Attendee`) enforced across both Blazor routes and Minimal API authorization policies.

---

## Tech Stack & Cloud Integrations

| Layer | Technology |
| :--- | :--- |
| **Backend & Frontend** | .NET 9 Web API (Minimal APIs + Scalar OpenAPI), Blazor Web App (Interactive Server), MudBlazor |
| **Database & Vector Search** | Neon Serverless PostgreSQL 17, EF Core 9, `pgvector` (768-dim cosine similarity + HNSW) |
| **Distributed Locking & Realtime** | Upstash Serverless Redis (`SET NX` TTL locks), ASP.NET Core SignalR |
| **AI Orchestration** | Microsoft Semantic Kernel, Google Gemini API |
| **Payments & Fulfillment** | Stripe Checkout & Webhooks (Strategy Pattern), QuestPDF, QRCoder, Resend, Twilio |
| **Identity & Media CDN** | Auth0 (OIDC + JWT RBAC), Cloudinary |
| **DevOps & Automated Testing** | Central Package Management (`Directory.Packages.props`), xUnit (9 integration/concurrency tests), Docker Alpine & Compose, GitHub Actions CI, Render |

---

## Automated Test Suite (`EventPulseAI.IntegrationTests`)

Run `dotnet test` from the repository root to execute **9 automated xUnit tests** covering:
* **High-Concurrency Seat Race (`50` simultaneous threads):** Proves strictly 1 buyer acquires the lock and 49 are rejected cleanly.
* **Cryptographic QR Tamper Detection:** Verifies HMAC-SHA256 signatures reject modified ticket payloads.
* **Active Payment Reconciliation & Auto-Expiry:** Verifies delayed webhooks self-heal on `/my-tickets` and abandoned sessions auto-cancel after 15 minutes.
* **Compensating & Organizer Refunds:** Verifies gate-scanned tickets are blocked from refund, mid-checkout race conditions trigger automatic refunds, and `charge.refunded` webhooks revoke QR passes and reopen seats via SignalR.

---

## Running Locally with Docker Compose

1. **Clone the repository:**
   ```bash
   git clone https://github.com
   cd EventPulseAI
   ```
2. **Configure `.NET User Secrets`** for `EventPulseAI.API` and `EventPulseAI.Web` (Postgres, Redis, Gemini, Auth0, Stripe, Cloudinary, Resend, Twilio, QrSigningSecret) and create a local `.env` file with `DEV_CERT_PASSWORD` and `USER_PROFILE_PATH`.
3. **Apply EF Core Migrations:**
   ```bash
   dotnet ef database update --project src/EventPulseAI.Infrastructure --startup-project src/EventPulseAI.API
   ```
4. **Build & Run Both Alpine Containers:**
   ```bash
   docker compose up --build -d
   ```
   * **Blazor Web UI:** `https://localhost:8081`
   * **API & Scalar Docs:** `https://localhost:5081/scalar/v1`
