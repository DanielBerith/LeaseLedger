# LeaseLedger

Backend for running leases: it keeps the leases, raises rent charges on time, allocates payments, and shows who owes what.

.NET 10 minimal APIs · EF Core 10 + SQLite · Domain / Application / Infrastructure / Api, plus unit and integration tests.

## Run it

Requires the .NET SDK 10.0.300 or later.

```bash
dotnet tool restore                      # restores the local dotnet-ef tool (only needed for migrations)
dotnet build
dotnet test
dotnet run --project src/LeaseLedger.Api # http://localhost:5080, OpenAPI at /openapi/v1.json
```

In Development the app applies migrations on startup and seeds demo data into an empty database
(`src/LeaseLedger.Api/leaseledger.db`). Delete that file to start again. `src/LeaseLedger.Api/LeaseLedger.Api.http` has sample requests.

New migration after a model change:

```bash
dotnet dotnet-ef migrations add <Name> --project src/LeaseLedger.Infrastructure --startup-project src/LeaseLedger.Api --output-dir Persistence/Migrations
```

## Layout

| Project | Holds |
|---|---|
| `LeaseLedger.Domain` | Entities and rules, no dependencies. Rent schedule, proration and payment allocation are plain classes (`Rent/`, `Payments/PaymentAllocator`, `Ledger/`). |
| `LeaseLedger.Application` | Use cases and DTOs. Talks to storage through `ILeaseLedgerDbContext` (provider-neutral EF Core). |
| `LeaseLedger.Infrastructure` | SQLite DbContext, migrations, audit capture, domain event dispatch, daily billing job, demo seed. |
| `LeaseLedger.Api` | Endpoints only: bind, call a service, return. Errors are RFC 9457 problem responses with a stable `code`. |

## Business rules

- **Billing is per calendar month.** Months the lease covers only partly are prorated by days (amount × days ÷ days in that month).
- **Escalation** applies on each anniversary of the start date, compounding, with each year's rent rounded to cents. If an anniversary falls mid-month, the days before it are billed at the old rate and the days from it at the new rate. A lease starting 29 February escalates on 28 February in other years.
- **Due date** is the payment due day (the last day of shorter months), never before the first billed day or after the last.
- **Charging** runs daily at 02:00 business time and on startup (`POST /api/billing/run` triggers it by hand). It raises every month due up to the current one that hasn't been charged, so a missed run catches up. A month is never charged twice: the code checks, and a unique database index enforces it.
- **Billing starts in the month a lease is activated.** A lease entered after it started is not back-billed for earlier months; those are assumed settled outside LeaseLedger. Activating a lease charges the current month immediately.
- **Payments** go to the oldest unpaid charge first (by due date). Any excess stays on the payment as credit and goes against the next charge raised.
- **Arrears** means at least one charge is unpaid after its due date. Days overdue count from the oldest such due date.
- **Lease states**: Draft → Active → Ended (automatically, after the last day) or Terminated (early, with a reason). Anything else is rejected with `409 Lease.InvalidTransition`. Only drafts can change rent, dates, unit or renter; active leases can change the due day and notes.
- **Overlap**: a unit can't have two active leases sharing a day. This is checked on activation, and an optimistic lock on the unit stops two concurrent activations from both succeeding.
- **Termination** takes an effective date (the last day rent is owed: today or earlier, not after the end date). Rent after that date is taken off: the final month is prorated, later months are reduced to zero, and anything already paid for those days becomes credit. Charges are reduced with a note, never deleted.
- **Money** is `decimal`, rounded to 2 places, midpoints away from zero, one currency (`Billing:Currency`).
- **Time** comes from `TimeProvider`. "Today" is the date in `Billing:TimeZone` (default UTC).

## Audit and events

- Every change to a lease, charge, payment or allocation writes an `AuditEntry` in the same transaction, with field-level before/after values and the actor (`api`, `system:billing-job`, `system:seed`). Read it with `GET /api/leases/{id}/audit`.
- Domain events are dispatched after the save commits: `ChargeRaised`, `LeaseWentIntoArrears`, `LeaseArrearsCleared`, `LeaseNearingExpiry` (once, `Billing:ExpiryNoticeDays` before the end), `LeaseActivated`, `LeaseTerminated`, `LeaseEnded`, `PaymentRecorded`. To react to one, implement `IDomainEventHandler<TEvent>` and register it. Delivery is in-process and at most once; add an outbox before notifications must be guaranteed.

## Room for the next features

- **Other charge types** (utilities, late fees, interest, deposits): `ChargeType` is stored as text, and `Charge` already has optional period fields. The one-per-month index applies to rent only.
- **Late fees and interest**: hook `LeaseWentIntoArrears`, or extend `LeaseBilling.Run`, which is the single daily pass per lease.
- **Refunds**: credit already lives on `Payment.UnappliedAmount`.
- **Renewals and amendments**: active-lease terms are locked on purpose, so renewals belong in their own flow rather than in edits.
- **User accounts and roles**: set `ActorContext` from the signed-in user. `POST /api/billing/run` should become operator-only.
- **Multi-tenancy**: "Renter" was chosen so "Tenant" stays free. Add a tenant id and a global query filter in `LeaseLedgerDbContext`.

## SQLite caveats

SQLite stores decimals as text, so money is summed and compared in memory, and unpaid charges are found through a stored `IsSettled` flag. Per-lease data is small, so this is fine for now. Revisit the reporting queries when moving to PostgreSQL or SQL Server.

## License

[MIT](LICENSE)
