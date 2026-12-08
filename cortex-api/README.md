# EstateHub API

.NET 8 Web API + EF Core, SQL Server. The server-side half of the Angular app,
which lives in its own folder beside this one:

```
C:\Users\Lenovo\cortex\
├── cortex-api\   <- this folder (backend)
│   ├── EstateHub.sln
│   ├── src\EstateHub.Api\
│   └── db\schema.sql
└── cortex-web\   <- the Angular app (frontend)
```

## Running it

Open `EstateHub.sln` in Visual Studio 2022 and press F5, or from a terminal:

```bash
cd src/EstateHub.Api
dotnet run
```

Swagger UI is at `/swagger` in development. The connection string in
`appsettings.json` points at LocalDB; change `ConnectionStrings:Default` for
SQL Express or a full instance.

On start-up the app applies migrations and seeds reference data. Set
`Database:MigrateOnStart` to `false` and run `dotnet ef database update` from
your pipeline instead once more than one instance can start at a time.

## Demo accounts

| Email                  | Password    | Role        |
| ---------------------- | ----------- | ----------- |
| superadmin@estate.com  | `Super@123` | superadmin  |
| owner@estate.com       | `Owner@123` | owner       |
| user@estate.com        | `User@123`  | user        |

Passwords are BCrypt-hashed at seed time. The column never holds plaintext.

## The catalogue is generated, not typed

`Data/seed/catalogue.json` holds all 3 groups, 16 sections, 60 categories and
289 services. It is **generated from the Angular `services-catalog.ts`** so the
two halves cannot drift apart. To regenerate after editing the catalogue:

```bash
# run from the frontend folder, ..\cortex-web
npx tsc src/app/core/services-catalog.ts --outDir <tmp> --module commonjs --target es2020
node <tmp>/emit.js <tmp> ../cortex-api/src/EstateHub.Api/Data/seed/catalogue.json
```

## Endpoints

### Public

| Method | Route | Notes |
| --- | --- | --- |
| POST | `/api/auth/login` | Returns a JWT and the account |
| GET | `/api/catalogue/cities` | Cached an hour |
| GET | `/api/catalogue/groups` | |
| GET | `/api/catalogue/categories?group=` | Services included |
| GET | `/api/catalogue/categories/{id}` | |
| GET | `/api/service-listings?category=&group=&city=` | **Approved only** |
| GET | `/api/service-listings/{id}` | Unapproved visible only to its owner and admins |
| POST | `/api/leads` | Anonymous enquiries allowed |

### Owner (`owner`, `superadmin`)

| Method | Route | Notes |
| --- | --- | --- |
| GET | `/api/service-listings/mine` | Any status |
| POST | `/api/service-listings` | Created `pending` — invisible to users until approved |
| POST | `/api/service-listings/set-state` | Withdraw or re-offer. Separate from moderation |
| POST | `/api/service-listings/remove` | Own listings only |
| GET | `/api/properties/mine?state=` | Any status |
| POST | `/api/properties` | Created `pending` |
| POST | `/api/properties/set-state` | Sold, rented, withdrawn, back on the market |
| GET | `/api/owner/moderation` | Pending / approved / rejected, for properties, services and rooms |
| GET | `/api/leads/inbox?status=` | |
| POST | `/api/leads/set-seen` | |
| POST | `/api/leads/set-status` | Stamps `RespondedAt` once |

### Super Admin (`superadmin`)

The approval queue. These are the only reads that return rows of every status —
everywhere else an unapproved submission is invisible, which is the point.

| Method | Route | Notes |
| --- | --- | --- |
| GET | `/api/admin/dashboard?days=14` | Everything the charts need, one call |
| GET | `/api/admin/properties?status=&category=&q=` | **Every status.** Pending sorts first |
| GET | `/api/admin/service-listings?status=&group=&q=` | **Every status.** Pending sorts first |
| GET | `/api/admin/moderation/counts` | How much is waiting, by kind |
| POST | `/api/admin/properties/set-status` | `{ id, status, reason }`. Returns the updated row |
| POST | `/api/admin/service-listings/set-status` | Rejecting **requires** a reason |
| GET | `/api/rooms/all?status=` | The same queue for rooms |
| POST | `/api/rooms/set-status` | |
| GET | `/api/admin/businesses` | With counts and completeness |
| GET | `/api/admin/businesses/{id}/detail` | Profile, whole book at any status, and enquiries |
| POST | `/api/admin/businesses/set-verified` | `{ businessId, verified }` |

Every write is a POST with its target in the body: the deployment target
rejects PUT, DELETE and PATCH.

## How a listing reaches a user

```
owner submits  ──▶  status = Pending          nobody browsing sees it
                         │
      Super Admin ───────┤
                         ├──▶ Approved        visible, if state is also Live
                         └──▶ Rejected        owner is shown RejectionReason
```

Two independent columns answer two different questions, and both must be right
for something to appear publicly:

- **`Status`** — has an administrator approved it? `Pending` on creation.
- **`State`** — is it still being offered? `Live`, or `Sold` / `Rented` /
  `Removed` once the owner closes or withdraws it.

A listing that is `Approved` but `Removed` stays in the owner's book and out of
the listings, which is why "it's approved but users can't see it" is a state
question, not a moderation one.

Each decision writes two things. The row carries the current answer —
`Status`, `ReviewedAt`, `ReviewedBy`, `RejectionReason` — so a list screen
can show where something stands without a correlated lookup per row. The
`moderation_event` table carries the history, so "why is this live?" still has
an answer after a later decision overwrites the row. `RejectionReason` is
cleared on approval and constrained to rejected rows in the database:

```sql
CHECK ([RejectionReason] IS NULL OR [Status] = 'Rejected')
```

## Two decisions worth knowing about

**An enquiry is one row.** `lead` holds what the customer wrote; `lead_recipient`
holds one row per business it reached, with that business's own pipeline status
and its own private notes. The customer's words cannot drift between copies, and
no business can read another's notes on the same enquiry. Every mutation loads
the recipient row scoped by `business_id`, so ownership is enforced by the query
rather than by a check someone can forget.

**Photos are URLs.** Upload to object storage with a pre-signed URL and POST the
key. Keep the browser-side downscale (1000px, JPEG 0.72) the Angular
`image.service.ts` already does.

## What is not built yet

- Property write endpoints (`POST /api/properties`) — the read model and DTOs
  exist; the controller does not.
- Business profile write endpoints — `SaveBusinessRequest` and
  `SaveCategoriesRequest` are defined but unwired.
- File upload / pre-signed URLs.
- Refresh tokens; the access token lasts 8 hours and that is all.
- The Angular app still talks to `localStorage`, not to this API.
