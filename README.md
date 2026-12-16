# Nexus Commerce

**A microservices e-commerce platform with an AI shopping assistant.**

Built with ASP.NET Core 8, React, SQL Server, RabbitMQ, Redis and Docker as the graduation project of the
**DEPI Full Stack .NET Web Developer** track, Round 5, group **ITC_SHR5_SWD5_S1**.

The project lives in [`Final-Project/nexus-commerce`](Final-Project/nexus-commerce).

---

## Project deliverables

| Deliverable | Link |
|---|---|
| Project video | [Watch on Google Drive](https://drive.google.com/file/d/1be7QEWMWo_0B1r8hvcy52oE9fqW5kGNW/view) |
| Infographic | [Open on Google Drive](https://drive.google.com/file/d/14JtFSpGpDw6LBQTr0e3O44EbQXGqogce/view) |
| Presentation | [Open on Google Drive](https://docs.google.com/presentation/d/1jBuJbS7WCJ_2n2mNAb2rms6sqJkQQgo8/edit) |
| Project booklet | [Open on Google Drive](https://drive.google.com/file/d/1t2at2ZWEHgkN1P5j1nmDlqMzEM8APied/view) |
| All deliverables | [Google Drive folder](https://drive.google.com/drive/folders/1-gVqvDNHLRvA2HaflqhVjVPp9cTrWKZL) |

---

## Features

**Storefront**
- Browse 8 categories and 32 products, with search, filters, product details, specs and customer reviews.
- Wishlist, shopping cart and checkout with **cash on delivery** or **card payment through Paymob** (test mode).
- Order confirmation emails to the customer and an alert email to the store owner.
- Order tracking: Pending, Awaiting payment, Confirmed, Shipped, Delivered.
- English and Arabic (right to left), with light and dark mode.

**AI shopping assistant**
- A chat assistant on every page that searches, explains and compares products using live catalog, stock and rating data.
- Works with an OpenAI-compatible model or Anthropic, and falls back to a rule-based assistant (English and Arabic) when no API key is set.
- Read-only by design: it can only call four tools (`search_products`, `get_product_details`, `compare_products`, `list_categories`), and it warns when a price in its answer does not match the catalog.

**Admin dashboard**
- Manage products, categories, stock, orders, users, reviews, payments and notifications.
- Mark orders shipped or delivered and mark cash collected.
- Service health monitoring for every microservice.

---

## Architecture

```
Browser ── Frontend (React, nginx :3000) ──► API Gateway (YARP :5100: JWT, CORS, rate limits)
                                                   │
        identity · catalog · inventory · cart · orders · payments · notifications · reviews · ai-assistant
                                                   │
        RabbitMQ topic exchange "nexus.events" (outbox / inbox, retries, dead-letter queues)
        SQL Server: one database per service (nexus_<service>)      Redis: category cache
```

- **9 independent microservices**, each with its own database, behind a **YARP API gateway**.
- **Event-driven order saga** over RabbitMQ:
  `OrderCreated → InventoryReserved → PaymentAuthorized → OrderConfirmed`.
  On failure the order is cancelled and the reserved stock is released.
- **Reliable messaging** with the outbox and inbox patterns; a failing message is retried 3 times, then moved to a dead-letter queue.
- **No overselling**: stock updates use optimistic concurrency (row version).
- **Security**: JWT (HS256) with roles, server-side authorization on every admin API, rate limiting on the gateway and on sign-in, Paymob callbacks verified with HMAC.
- **14 Docker containers** started with one Docker Compose command.

---

## Tech stack

| Layer | Technologies |
|---|---|
| Backend | C#, ASP.NET Core 8 minimal APIs, Entity Framework Core, YARP |
| Data and messaging | SQL Server, RabbitMQ, Redis |
| Frontend | React 18, TypeScript, Vite, Tailwind CSS, React Router, Zustand |
| AI | OpenAI-compatible or Anthropic API, rule-based fallback |
| Payments and email | Paymob (test mode), cash on delivery, SMTP email |
| DevOps | Docker, Docker Compose, health checks, structured JSON logs |
| Testing | xUnit, Vitest, Python smoke test |

---

## Run it locally

**Requirements:** Docker Desktop with at least 8 GB of RAM for Docker, and free ports 3000, 5100–5109, 1433, 5672, 15672 and 6379.

```bash
git clone https://github.com/mohamed9500/Microservices-Based-E-Commerce-Ecosystem-with-Ai-chatbot.git
cd Microservices-Based-E-Commerce-Ecosystem-with-Ai-chatbot/Final-Project/nexus-commerce

cp .env.example .env
# Edit .env and set at least:
#   MSSQL_SA_PASSWORD   (strong password)
#   JWT_SIGNING_KEY     (32+ characters, e.g. openssl rand -base64 48)
#   ADMIN_EMAIL / ADMIN_PASSWORD   (your own development admin account)
# Optional: AI_API_KEY, Paymob test keys, SMTP settings

docker compose up --build -d
```

The first start takes a few minutes. The services create their databases and seed the sample data automatically.

| Open | URL |
|---|---|
| Storefront | http://localhost:3000 |
| API gateway | http://localhost:5100 |
| Swagger (per service) | http://localhost:5101/swagger … http://localhost:5109/swagger |
| RabbitMQ dashboard | http://localhost:15672 |

To stop: `docker compose stop`. To remove everything including data: `docker compose down -v`.

More setup details are in [`Final-Project/nexus-commerce/README.md`](Final-Project/nexus-commerce/README.md).

---

## Tests

The repository contains 118 backend tests (xUnit) and 27 frontend tests (Vitest).

```bash
cd Final-Project/nexus-commerce

dotnet test tests/backend                  # backend unit + in-process API tests
cd frontend && npm install && npm test     # frontend tests
```

An end-to-end smoke test for the running stack is in `tests/integration/smoke_test.py`.

---

## Team

| Name | Role |
|---|---|
| Ahmed Yasseen Ibrahim Mohamed | Team Leader + Analyst |
| Mohamed Ebrahem Mohamed Hafez | Backend Developer |
| Samar Ibrahim Abdelbaky Amer | Database + Integration |
| Fares Ahmed Mohamed Elsayed | UI/UX + Frontend |
| Menna Hassan Ibrahim Eldesouky | Tester |

**Supervisor:** Eng. Ibrahim Abd-Elhamid

**Program:** Digital Egypt Pioneers Initiative (DEPI), Full Stack .NET Web Developer, Round 5, group ITC_SHR5_SWD5_S1.

---

## Repository layout

```
Final-Project/
  nexus-commerce/      the graduation project (services, gateway, frontend, tests, docker-compose.yml)
Mini-Project/
  Number Guessing Game/
  Student Grades Manager/
```
