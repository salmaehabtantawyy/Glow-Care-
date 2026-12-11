# GlowCare Marketplace: foundation increment

ASP.NET Core (.NET 10) API, React + TypeScript front end, EF Core + Azure SQL.

## Project documentation
## glow care
[System analysis and design](docs/GlowCare_Complete_Project_Documentation.docx)

## What is included
##ss
| Use case | Status |
|---|---|
| 1 Register and verify account | Done |
| 2 Log in, role-based access | Done |
| 14 Register store and upload documents | Done |
| 17 Register delivery personnel and upload documents | Done |
| 21 Approve or reject registrations (reason and email) | Done |
| A1 Search and filter products by brand, price, category and seller rating | Done |
| A2 Compare matching products and store delivery fees | Local MVP |
| A3 Store default and area delivery fees shown before checkout | Done |
| A4 Full order status tracking timeline | Done |
| A5 Customer confirms receipt and completes delivery | Done |
| A6 Product and store ratings/reviews after receipt | Done |
| A7 Persisted order-linked complaints | Done |
| A8 Customer cancellation until courier pickup | Done |
| B9 Catalog expiry date and persisted store/area delivery fees | Done |
| B10 Store alerts, mark-ready flow and alternative proposals | Done |
| C11 Courier picked-up/in-transit/arrived status updates | Done |
| C12 Delivery failure/return exceptions and administrator resolution | Done |
| D13 Account listing, suspension/reactivation and expiry suspension | Done |
| D14 Complaint queue, 48-hour target, classification, reply and decision | Done |
| D15 Filterable administrator order monitoring | Done |
| Store inventory, low-stock alerts and checkout | Local MVP |
| Courier order claiming, area coverage, GPS tracking and chat | Local MVP |
| Customer delivery details, order history and courier reviews | Local MVP |
| 3-13, 15, 16, 18-20, 22-25 | Not started |

Also: English (default) and Arabic (RTL), responsive layout, encrypted document uploads, and an email outbox with retries. Checkout uses cash on delivery; no online payment provider is connected. Customer destination pins and opt-in courier GPS updates are displayed with OpenStreetMap. Order chat is persisted and refreshed by polling.
Store owners can add up to five JPEG, PNG, or WebP photos per product (5 MB each); photos are encrypted at rest and shown on storefront product cards.
In Development, verified customers browse backend-persisted demo storefronts/products and can place local orders. Inventory decrement and order creation share a transaction/concurrency check; store owners see low-stock warnings and can edit products/quantities. Customers can provide address and phone numbers, follow orders, chat with the assigned courier, and review completed deliveries. Couriers can choose unassigned orders within their governorate/area or nationwide, share GPS only while they opt in for an active order, and see completed-delivery and review metrics. Store legal documents and the front/back of delivery IDs are collected during registration and encrypted at rest.
Development creates demo customer/store/delivery accounts and inventory on startup. Demo store and delivery accounts are approved in Development only. Administrator accounts can sign in at `/admin/login` to review registrations.

## Verification status

| Part | Status |
|---|---|
| Core logic | 29 tests pass, including concurrent stock/order persistence |
| API and React app | JSON-store and SQL Server builds pass; React type-check/build passes |
| `GlowCare.Infrastructure.SqlServer` (EF Core) | Existing migrations applied to local SQL Server Express; not applied to a live or production database |
| `infra/main.bicep` | **Not validated or deployed** |
| Real SMTP delivery | Not tested |

## Run locally (no database needed)

Needs the .NET 10 SDK and Node 22.

    cd web && npm install && npm run build && cd ..
    export InitialAdmin__Email=admin@example.com
    export InitialAdmin__Password='choose-a-password'
    dotnet run --project src/GlowCare.Api -p:UseSqlServer=false

Open http://localhost:5080. Emails are written to `src/GlowCare.Api/App_Data/emails/`; open the verification link from there.
(PowerShell: `$env:InitialAdmin__Email="admin@example.com"`.)

For front-end development, run `npm run dev` in `web/` alongside the API. Emailed links still point to `GlowCare:PublicBaseUrl`.

Tests: `dotnet run --project tests/GlowCare.Tests`

Local demo accounts (Development only):

| Role | Email | Password |
|---|---|---|
| Customer | `customer.demo@glowcare.test` | `GlowCareDemo123!` |
| Rose & Root store | `demo.store@glowcare.test` | `GlowCareStoreDemo123!` |
| Olive Bloom store | `demo.olive@glowcare.test` | `GlowCareStoreDemo123!` |
| Petal Beauty store | `demo.petal@glowcare.test` | `GlowCareStoreDemo123!` |
| Delivery | `demo.delivery@glowcare.test` | `GlowCareDeliveryDemo123!` |

Use the areas configured in `appsettings.Development.json` for checkout and delivery coverage.

## Switch on SQL Server

    dotnet build src/GlowCare.Api
    dotnet tool install --global dotnet-ef

Then set `ConnectionStrings__GlowCare` and either set `Database__MigrateOnStartup=true` or run
`dotnet ef database update --project src/GlowCare.Infrastructure.SqlServer`.

The `AddMarketplaceOrdersAndInventory` migration creates the account, document, email, product, order, chat, and review tables; `AddProductImages` adds product-photo metadata. These migrations have not been applied against a live SQL Server. For future model changes, add a new migration with `dotnet ef migrations add <Name> --project src/GlowCare.Infrastructure.SqlServer`.

## Run with local SQL Server

The following local setup was verified on SQL Server Express. It is only for local development and does not change Azure or hosted database configuration.

1. Install/start SQL Server (SQL Server Express or Developer edition). For a separate machine, use Windows-integrated local authentication or SQL authentication as applicable.
2. Set `ConnectionStrings__GlowCare` only in the process environment or with .NET user secrets; never commit the connection string or password.

   Windows SQL Server Express with integrated authentication:

       $env:ConnectionStrings__GlowCare="Server=localhost\SQLEXPRESS;Database=GlowCare;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True"

   SQL authentication example:

       $env:ConnectionStrings__GlowCare="Server=localhost,1433;Database=GlowCare;User ID=sa;Password=<strong-password>;Encrypt=True;TrustServerCertificate=True"

   The password placeholder above must be supplied locally and never committed.

3. Install the EF tool if it is missing:

       dotnet tool install --global dotnet-ef

4. Apply migrations:

       dotnet ef database update --project src/GlowCare.Infrastructure.SqlServer --startup-project src/GlowCare.Api

   Alternatively, set `Database__MigrateOnStartup=true` and start the API.

5. Start the API against the local database:

       $env:ASPNETCORE_ENVIRONMENT="Development"
       $env:InitialAdmin__Email="admin@example.com"
       $env:InitialAdmin__Password="<choose-a-local-password>"
       dotnet run --project src/GlowCare.Api --urls http://127.0.0.1:5080

The existing migrations create `Accounts`, `AccountDocument`, `Emails`, `Products`, `MarketplaceProductImage`, `Orders`, `OrderItems`, `ChatMessages`, and `DeliveryReviews`. Restarting the API retains Development seed accounts and products. The database setup and migrations were verified locally only and have not been applied to any live or production database.

## Deploy to Azure

1. Create the migration above (required: there is none in this package).
2. `az deployment group create -g <group> -f infra/main.bicep` (it prompts for the parameters).
3. `cd web && npm ci && npm run build && cd ..`
4. `dotnet publish src/GlowCare.Api -c Release -o publish`, zip the contents of `publish/`, then
   `az webapp deploy -g <group> -n <app> --src-path app.zip --type zip`
5. Set the delivery areas as app settings: `GlowCare__Areas__0__Code`, `__En`, `__Ar`, and so on.
   Without areas, couriers cannot register.

Before going live:

- Move secrets to Key Vault, and use a managed identity for SQL.
- Configure and apply the SQL migration before enabling SQL persistence; the Development JSON file is not suitable for real customer or identity data.
- Review Egyptian privacy/identity-document retention requirements and provide a privacy notice/consent before collecting real national-ID scans or live GPS.
- Confirm order/payment/legal terms. Online payments and real-time SignalR chat are not enabled in this MVP.
- Documents are stored under `/home/data`. SQL backups do **not** cover them; back them up separately or move
  `IDocumentStorage` to Blob Storage.
- Keep a safe copy of the document key.
- Run one instance. With several, emails can be sent twice and cookie keys and rate limits need shared setup.
- Check the per-address rate limit behind the Azure front end.

## Choices made where the specification is silent

All are settings under `GlowCare` or `Limits`, or easy to change.

- Password: at least 8 characters. Verification link: valid 24 hours, can be resent.
- Documents: PDF, JPG or PNG; 5 MB per file; 5 files per type; 30 MB per request.
- Vehicle details are a text field, not a file.
- All three store document kinds are required.
- Pending or rejected store owners and couriers can log in to see their status, but cannot operate.
- Registrations appear for review only after the email is verified.
- The first administrator is created from configuration.
- The areas in `appsettings.Development.json` are placeholders.
- A store's default delivery fee and estimated time apply unless it defines an area override. The checkout recomputes fees from persisted store settings and adds them to the merchandise subtotal.
- Product expiry is stored as an optional UTC date/time and expired products are excluded from checkout.
- Store alerts are persisted in-app records; new orders also create an outbox email for the store owner. Alternative proposals require the customer to accept or decline, and acceptance replaces the unavailable item.
- Courier failures record a reason and exception time. Administrators can reschedule, return, refund or cancel the remaining delivery step and retain a recorded decision.
- Suspended accounts may not log in or operate. Administrators record a reason; expired account documents can automatically suspend a store or courier account.
- Complaints target resolution within 48 hours. The queue is ordered by target time, with overdue records retained as such until resolved or rejected.
- Administrator order monitoring filters by destination area, order status and created date, and includes customer, store and courier names.

## Open questions

- Which delivery areas exist, and should administrators edit them in the app?
- Registration collects no phone number, yet the delivery-exception and failed-payment flows involve calling or
  contacting the customer. Where should the number come from?
- May a rejected applicant resubmit? At present there is no way to.
- Should never-verified accounts expire, so the email can be registered again?

Administrator-decided rules will be handled case by case, recording amount, fee responsibility and reason,
in the cancellation and complaint increments.

## Layout

    src/GlowCare.Core                       domain, services, interfaces, development store
    src/GlowCare.Api                        HTTP API, security, hosting; serves the built front end
    src/GlowCare.Infrastructure.SqlServer   EF Core persistence
    web                                     React front end
    tests/GlowCare.Tests                    console test runner
    infra/main.bicep                        Azure resources
