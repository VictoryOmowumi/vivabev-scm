# VivaBev SCM

[![CI](https://github.com/VictoryOmowumi/vivabev-scm/actions/workflows/ci.yml/badge.svg)](https://github.com/VictoryOmowumi/vivabev-scm/actions/workflows/ci.yml)

Enterprise supply chain management platform for VivaBev Beverages Ltd., a fictional beverage manufacturer.
A portfolio project built as a modular monolith: ASP.NET Core 10, EF Core, SQL Server, and a React frontend.

## Modules

| Module | What it covers |
| --- | --- |
| Identity and Organisation | Sign-in, roles and permissions, departments, cost centres, sites |
| Catalogue | Items, categories, units of measure |
| Suppliers | Onboarding, approval workflow, category approvals, contacts and addresses |
| Procurement | Requisitions with budget checks and approvals, RFQs, quotation evaluation and award, purchase orders |
| Inventory | Goods receipts, stock ledger, stock requests (approved, then issued and charged to the cost centre's budget at average cost), stock counts |
| Finance | Budgets and commitments, supplier invoices with three-way matching, payment |
| Reporting | Spend by month, supplier and category; budget use; delivery and cycle times; invoice aging |
| Copilot | An assistant that answers from live data through read-only tools, as the signed-in user, and drafts comments and notes |

Shared building blocks: approvals (multi-step, escalation instead of self-approval), document numbering, and an audit trail: field-by-field history of suppliers, requisitions, purchase orders, budgets and invoices, saved in the same transaction as the change.

## Run it locally

Prerequisites: Docker Desktop, .NET 10 SDK.

    docker compose -f infra/local/docker-compose.yml up -d
    dotnet tool restore
    dotnet run --project src/api/VivaBev.Api.Host

In a second terminal (needs Node 26 LTS):

    cd src/web
    npm install
    npm run dev

Then open http://localhost:5174. Start the API with `--launch-profile https`.

### Copilot (optional)

Copilot calls any OpenAI-compatible model API. It's configured for Gemini first and Groq as the fallback, both of which have free tiers. Get a key from each (aistudio.google.com and console.groq.com), then:

    dotnet user-secrets set "Copilot:Providers:0:ApiKey" "<gemini key>" --project src/api/VivaBev.Api.Host
    dotnet user-secrets set "Copilot:Providers:1:ApiKey" "<groq key>" --project src/api/VivaBev.Api.Host

Models and endpoints are in `appsettings.json` under `Copilot`. With no keys, the Copilot page explains how to set it up.

See `docs/` for the product definition, architecture and data model.