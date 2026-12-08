# 10-Week Roadmap: AI-Powered Event Ticketing & Venue Management SaaS

**Tech Stack:** .NET 9, Blazor Web App (MudBlazor), Clean Architecture, PostgreSQL + `pgvector`, Redis, SignalR, MassTransit (RabbitMQ), Semantic Kernel, Stripe Connect, Auth0, Mapbox, Twilio, Resend, Docker.

---

## Zero-Cost Tech Stack & Free Developer Tiers

| Layer | Technology / Service | Cost / Free Tier Details |
| :--- | :--- | :--- |
| **Backend & Frontend** | .NET 9 Web API + Blazor Web App | Free & Open Source |
| **Database & Vector Search** | PostgreSQL + `pgvector` (Docker) | Free local container |
| **Caching & Seat Locks** | Redis (Docker) | Free local container |
| **Message Broker** | RabbitMQ + MassTransit (Docker) | Free local container |
| **Media & Ticket Storage** | Cloudinary Free Tier or Azurite | 25 free monthly credits / Free local emulator |
| **Authentication** | Auth0 Free Tier | Up to 25,000 MAUs, OIDC, Social Login & RBAC |
| **Payments & Payouts** | Stripe Connect (Test Mode) | Free forever in sandbox + Stripe CLI for webhooks |
| **AI & Semantic Search** | Semantic Kernel + Ollama (`llama3.2`) | 100% free local LLM (or Google AI Studio free tier) |
| **Maps & Geolocation** | Mapbox Free Tier | 50,000 free map loads & geocoding requests/month |
| **Email & SMS** | Resend + Twilio Trial | 3,000 free emails/mo + free trial SMS credits |
| **Observability** | .NET Aspire Dashboard (Docker) | Free OpenTelemetry tracing & structured logs |

---

## Solution Folder Structure (Clean Architecture)

```text
├── src/
│   ├── EventPulse.Domain/              # Entities (Event, Venue, Seat, Order, Ticket), Domain Events
│   ├── EventPulse.Application/         # MediatR CQRS, FluentValidation, DTOs, Interfaces
│   ├── EventPulse.Infrastructure/      # EF Core, pgvector, Redis Locks, MassTransit, External APIs
│   ├── EventPulse.API/                 # Minimal APIs/Controllers, SignalR Hubs, Stripe Webhooks
│   └── EventPulse.Web/                 # Blazor Web App + MudBlazor + Interactive Seat Map
├── tests/
│   └── EventPulse.IntegrationTests/    # xUnit + Testcontainers (Concurrency & Checkout tests)
└── docker-compose.yml                  # PostgreSQL (pgvector), Redis, RabbitMQ, Ollama, Aspire
```

---

## Phase 1: Foundation & Local Cloud Infrastructure (Weeks 1–2)
**Goal:** Establish Clean Architecture, spin up Docker containers, and scaffold the Blazor frontend.

- [ ] **Local Docker Environment:** Create `docker-compose.yml` with `pgvector/pgvector:pg16`, `redis:alpine`, `rabbitmq:3-management`, `ollama/ollama`, and `mcr.microsoft.com/dotnet/aspire-dashboard`.
- [ ] **Solution Scaffolding:** Set up the 5 projects (`Domain`, `Application`, `Infrastructure`, `API`, `Web`) and configure dependency injection rules.
- [ ] **Blazor & UI Setup:** Configure the Blazor Web App with **MudBlazor** for responsive layouts, dashboards, and forms.
- [ ] **Database Schema & EF Core:** Design core entities (`Organizer`, `Venue`, `Event`, `TicketTier`, `Seat`, `Order`, `Ticket`) and apply initial EF Core migrations.

---

## Phase 2: Identity, Venue Management & Maps Integration (Weeks 3–4)
**Goal:** Secure the platform with role-based access and integrate geolocation features.

- [ ] **Auth0 Integration:** Set up OIDC authentication in Blazor and JWT Bearer validation in the API, including Google/GitHub social login.
- [ ] **Role-Based Access Control (RBAC):** Implement roles for `Attendee`, `Organizer`, and `ScannerStaff`.
- [ ] **Venue & Seat Layout Builder:** Build organizer screens to create venues, define seating sections/rows, and configure ticket pricing tiers.
- [ ] **Mapbox Geolocation:** Integrate **Mapbox API** to autocomplete venue addresses, save latitude/longitude coordinates, and display interactive venue maps on event pages.

---

## Phase 3: High-Concurrency Seat Locking & Real-Time Updates (Weeks 5–6)
**Goal:** Solve real-world ticketing concurrency challenges using Redis and SignalR.

- [ ] **Redis Distributed Locking:** Implement temporary 10-minute seat reservations in **Redis** (`SETNX` / RedLock pattern) so two users cannot book the same seat simultaneously.
- [ ] **Background Expiration Cleanup:** Configure a background worker to release expired seat holds automatically if checkout is not completed.
- [ ] **Real-Time Seat Map with SignalR:** Build an interactive Blazor seat map connected to a **SignalR Hub** that broadcasts live seat status changes (`Available`, `Reserved`, `Sold`) to all active viewers.

---

## Phase 4: Stripe Payments, Event-Driven Workers & QR Tickets (Weeks 7–8)
**Goal:** Process payments reliably and decouple post-purchase workflows via RabbitMQ.

- [ ] **Stripe Connect Checkout:** Integrate **Stripe Checkout** (Test Mode) with destination charges to simulate splitting ticket revenue between the platform and event organizers.
- [ ] **Reliable Webhook Handling:** Expose `/api/webhooks/stripe`, verify webhook signatures using the **Stripe CLI**, and handle `checkout.session.completed` idempotently.
- [ ] **MassTransit + RabbitMQ Consumers:** Publish an `OrderPaidEvent` upon payment confirmation to trigger asynchronous consumers:
  - **Ticket Generator Consumer:** Generates a PDF ticket with a cryptographically signed QR code (`QRCoder` + `QuestPDF`).
  - **Notification Consumer:** Sends the PDF ticket via **Resend** (email) and a booking alert via **Twilio** (SMS).
- [ ] **Mobile QR Scanner Page:** Build a lightweight Blazor page for `ScannerStaff` to validate attendee QR codes at venue entry and prevent duplicate check-ins.

---

## Phase 5: AI Event Assistant, Semantic Search & DevOps (Weeks 9–10)
**Goal:** Add AI differentiation, production observability, and automated testing.

- [ ] **AI Event Copywriter:** Use **Microsoft Semantic Kernel** (connected to local Ollama) to help organizers auto-generate event descriptions, tags, and promotional summaries.
- [ ] **Semantic Event Discovery (`pgvector`):** Generate vector embeddings for event titles/descriptions and store them in PostgreSQL `pgvector` so users can search naturally (e.g., *"hands-on cloud workshops this weekend"*).
- [ ] **Google Calendar Sync:** Add a one-click "Add to Google Calendar" integration on the attendee ticket confirmation page.
- [ ] **Observability & CI/CD:** Wire up **Serilog** and **OpenTelemetry** to trace a full ticket purchase across Blazor, Redis, RabbitMQ, and PostgreSQL inside the Aspire Dashboard. Add **xUnit + Testcontainers** concurrency tests and a **GitHub Actions** build pipeline.
