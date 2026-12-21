# VivaBev SCM

[![CI](https://github.com/VictoryOmowumi/vivabev-scm/actions/workflows/ci.yml/badge.svg)](https://github.com/VictoryOmowumi/vivabev-scm/actions/workflows/ci.yml)

Supply chain management for **VivaBev Beverages Ltd.**, a fictional Nigerian drinks manufacturer: from "I need
something" to "the supplier has been paid", with approvals, budgets, stock and an AI assistant along the way.

A portfolio project, built as a modular monolith on ASP.NET Core 10, EF Core and SQL Server, with a React 19
front end. The company, people and data are invented.

**Live demo: [vivabev-scm.duckdns.org](https://vivabev-scm.duckdns.org)**. Sign in as any [demo user](#demo-users); the password for all of them is `Demo@2026!`.

![Dashboard](docs/screenshots/dashboard.png)

| Approvals | Copilot |
| --- | --- |
| ![Approvals inbox](docs/screenshots/approvals.png) | ![Copilot answering from live data](docs/screenshots/copilot.png) |
| **Purchase order with its history** | **Reports** |
| ![Purchase order](docs/screenshots/purchase-order.png) | ![Spend reports](docs/screenshots/reports.png) |

## What it does

```mermaid
flowchart LR
    R[Requisition] -->|budget check| A{Approvals}
    A -->|approved| S[RFQ and quotations]
    S -->|award approved| PO[Purchase order]
    PO --> GR[Goods receipt]
    GR --> ST[(Stock)]
    PO --> INV[Supplier invoice]
    GR --> INV
    INV -->|three-way match| PAY[Payment]
    ST --> SR[Stock request] -->|approved| ISS[Issue]
    A -. commits .-> B[(Budgets)]
    ISS -. charges .-> B
    INV -. spends .-> B
```

- **Requisitions** are checked against the cost centre's budget. They then go through an approval chain set by the
  amount: line manager, then head of department above ₦5m, managing director above ₦25m, and Finance if it's over
  budget.
- **Sourcing:** RFQs go to approved suppliers for the category. Quotations are scored against weighted criteria, and
  the award is approved before a purchase order can be raised.
- **Purchase orders** are issued, received against (in part or in full), closed short or cancelled.
- **Supplier invoices** are matched three ways (order, receipt, invoice). Mismatches are held for Finance.
- **Budgets** follow money through each stage: committed on approval, then spent on invoice or stock issue.
- **Stock:** goods receipts, a stock ledger at average cost, and stock counts with variance posting. Stock requests
  are approved and then charged to the requesting cost centre.
- **Reports:** spend by month, supplier and category; budget use; delivery and cycle times; invoice aging.
- **Copilot** answers questions from live data ("Which purchase orders are late?") and drafts comments and
  justifications. It only reads, and only what the person asking is allowed to see.
- **Notifications** in the app and by email: approvals waiting for you, decisions on your requests, late orders.
- **History** on every key record: who changed which field, from what to what.

## Engineering highlights

| | |
| --- | --- |
| **Modular monolith** | Eight business modules and four shared building blocks; each one that stores data has its own schema and `DbContext`. Modules talk only through small contract interfaces (`IBudgets`, `IApprovals`, `ISupplierQueries`…), never each other's tables. |
| **Cross-module transactions** | Approving a requisition updates Approvals, Procurement and Finance in one transaction, on one shared connection per request. |
| **Approval engine** | Policy-driven steps with amount thresholds and over-budget-only steps. Nobody approves their own document: such steps escalate to someone else. One engine serves requisitions, RFQ awards and stock requests. |
| **Concurrency** ([ADR 0001](docs/architecture/adr/0001-aggregate-concurrency.md)) | A change anywhere in an aggregate bumps its root's `rowversion`, so two people editing one order can't both win. Stock issues take a per-item application lock, so stock can't go below zero. |
| **Audit trail** ([ADR 0002](docs/architecture/adr/0002-audit-trail.md)) | `[Audited]` aggregates get field-by-field history, captured from EF's change tracker and written in the same transaction as the change. |
| **Notifications** ([ADR 0003](docs/architecture/adr/0003-notifications.md)) | One table is both the bell and an email outbox. A background job sends the email, so no request waits on SMTP. |
| **AI assistant, read-only** | Tool calling over an OpenAI-compatible API. Eleven read-only tools run as the signed-in user, with the same visibility rules as the screens. Gemini is the main model, with Groq as the fallback. Conversations are stored per user. |
| **Visibility rules** | Requesters see their own documents, managers their department's, and approvers anything they're asked to decide. The rules are enforced in the API, not just hidden in the UI. |
| **Tests and CI** | 150+ xUnit tests on domain rules and services. CI builds and tests, checks every `DbContext` has no model changes missing a migration, then lints and builds the front end. |
| **Honest trade-offs** | [`docs/revisit.md`](docs/revisit.md) lists what's deliberately simple today, why that's fine, and when it wouldn't be. |

## Tech stack

**API:** .NET 10, ASP.NET Core minimal APIs, EF Core 10, SQL Server 2022, ASP.NET Core Identity (cookie auth,
role-based permissions), xUnit.
**Web:** React 19, TypeScript, Vite, Tailwind CSS 4, Radix UI (shadcn), TanStack Query, React Router, oxlint.
**AI:** Gemini and Groq through their OpenAI-compatible endpoints, called with plain `HttpClient`.
**Tooling:** Docker Compose for SQL Server, GitHub Actions.

## Architecture

```mermaid
flowchart TB
    web[React app] -->|/api, same-origin cookie| host[VivaBev.Api.Host]
    subgraph modules[Modules: one schema each]
        identity[Identity and Organisation]
        catalogue[Catalogue]
        suppliers[Suppliers]
        procurement[Procurement]
        inventory[Inventory]
        finance[Finance]
        reporting[Reporting]
        copilot[Copilot]
    end
    subgraph shared[Shared building blocks]
        approvals[Approvals]
        numbering[Numbering]
        audit[Audit]
        notifications[Notifications]
    end
    host --> modules
    host --> shared
    modules --> db[(SQL Server)]
    shared --> db
    copilot -->|tool calls| llm[Gemini / Groq]
    notifications -->|outbox| smtp[Email]
```

| Module | What it covers |
| --- | --- |
| Identity and Organisation | Sign-in, roles and permissions, departments, cost centres, sites |
| Catalogue | Items, categories, units of measure |
| Suppliers | Onboarding and approval, category approvals, contacts and addresses |
| Procurement | Requisitions, RFQs, evaluation and award, purchase orders, late-order reminders |
| Inventory | Goods receipts, stock ledger, stock requests and issues, stock counts |
| Finance | Budgets and commitments, supplier invoices with three-way matching, payment |
| Reporting | Cross-module reports built from each module's read-only facts |
| Copilot | The assistant, its tools and conversation history |

```
src/api/
  VivaBev.Api.Host/        composition root: wires modules, auth, endpoints
  VivaBev.SharedKernel/    entities, permissions, errors: no dependencies
  VivaBev.Infrastructure/  persistence plumbing: shared connection, auditing, concurrency
  Modules/<Name>/          VivaBev.<Name> (domain, application, endpoints, EF) + .Contracts
  Shared/                  Approvals, Numbering, Audit, Notifications
src/web/src/features/      one folder per area of the app
tests/                     one test project per module
docs/                      ADRs and docs/revisit.md
```

## Run it locally

You need Docker Desktop, the .NET 10 SDK, and the Node version in `src/web/.nvmrc`.

1. **Start SQL Server.** Copy `infra/local/.env.example` to `infra/local/.env`, choose a password, then run:

       docker compose -f infra/local/docker-compose.yml up -d

2. **Point the API at it.** The connection string goes in user-secrets, not in the repo:

       dotnet user-secrets set "ConnectionStrings:VivaBev" "Server=localhost,1433;Database=VivaBev;User Id=sa;Password=<your password>;TrustServerCertificate=True" --project src/api/VivaBev.Api.Host

3. **Create the schemas.** Run `./scripts/migrate.ps1` (Windows) or `./scripts/migrate.sh` (macOS or Linux).

4. **Run the API:**

       dotnet run --project src/api/VivaBev.Api.Host --launch-profile https

   In development it seeds demo users, departments, budgets, catalogue, suppliers and approval policies.
   The API reference is at https://localhost:7120/scalar/v1.

5. **Run the web app** in a second terminal:

       cd src/web
       npm install
       npm run dev

   Then open http://localhost:5174.

### Demo users

Every demo user's password is `Demo@2026!`.

| Sign in as | Who | Try |
| --- | --- | --- |
| `requester@vivabev.example` | Chinedu Okeke, IT analyst | Raise a requisition or a stock request |
| `manager@vivabev.example` | Funmi Adeleke, Head of IT | Approve your team's requests |
| `buyer@vivabev.example` | Yusuf Bello, procurement officer | RFQs, quotations, purchase orders |
| `procurement.manager@vivabev.example` | Grace Etim, procurement manager | Award approvals, suppliers |
| `warehouse@vivabev.example` | Samuel Odu, warehouse officer | Receive goods, issue stock, count |
| `finance@vivabev.example` | Amaka Nwachukwu, finance officer | Budgets, invoices, payments |
| `md@vivabev.example` | Babatunde Ogunleye, managing director | Large approvals, reports |
| `admin@vivabev.example` | Tolu Adebayo, administrator | Holds every permission: see it all |

### Email (optional)

In development, notification emails are saved as `.eml` files in `src/api/VivaBev.Api.Host/mail/`. Open them in any
mail app. To send real email, set `Notifications:Email:Mode` to `Smtp` and add the server under
`Notifications:Email:Smtp`, keeping the password in user-secrets.

### Copilot (optional)

Copilot works with any OpenAI-compatible model API. It's configured for Gemini first and Groq as the fallback;
both have free tiers. Get a key from each (aistudio.google.com and console.groq.com), then:

    dotnet user-secrets set "Copilot:Providers:0:ApiKey" "<gemini key>" --project src/api/VivaBev.Api.Host
    dotnet user-secrets set "Copilot:Providers:1:ApiKey" "<groq key>" --project src/api/VivaBev.Api.Host

Without keys, the Copilot page explains how to set it up. Free tiers may keep what's sent to them, so use demo data
only.

### Tests

    dotnet test
    cd src/web && npm run lint && npm run build

## Deployment

The whole app ships as one container: the React app is built into the API, which serves both. It runs on AWS: an
EC2 server with Caddy for HTTPS, SQL Server on RDS, images in ECR. GitHub Actions deploys every merge to `main`
once CI passes, through Systems Manager, signing in to AWS with OpenID Connect (no stored keys). The step-by-step
setup is in [`docs/deploy-aws.md`](docs/deploy-aws.md).

## How it was built

Designed and built by [Victory](https://github.com/VictoryOmowumi), working with an AI pair programmer (Claude). I set the scope, the business
rules and the architecture, reviewed every change, and ran, tested and merged each feature through pull requests.
The ADRs record the main decisions and why they were made.
