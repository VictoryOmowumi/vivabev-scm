# ADR 0002: Field-by-field audit trail

**Status:** accepted, December 2026

## Context

Every row records who created it and who last changed it, but not what changed. For suppliers, requisitions,
purchase orders, budgets and invoices, people need to see the old and new values: "who moved the payment terms from
30 to 45 days?", "who added that line after approval?". A history that can be missing changes is worse than none, so
it has to be saved with the change, not after it.

## Decision

- **Opt in per aggregate.** `[Audited]` on an aggregate root keeps its history, including changes to its parts (lines,
  contacts, commitments), which are filed under the root with a label such as "Line 2" or a contact's name.
  `[NotAudited]` leaves a property out.
- **Captured from EF's change tracker, not written by hand.** The auditing interceptor already runs before every save.
  It now also reads the added, changed and removed entries of audited aggregates: original and current values of
  each changed field, leaving out keys, parent links, row versions and the created/updated stamps. Services and
  domain code don't change, and a new field is audited as soon as it's mapped.
- **Same transaction as the change.** The history goes to one table, `audit.audit_entries`, through its own
  `AuditDbContext` on the request's shared connection. If the save is already in a transaction (a cross-module one,
  a stock lock), the history joins it. If not, the interceptor starts one before the save and commits it once the
  history is written. Either both are saved or neither is.
- **Read through the owning module.** Each module exposes `GET /{id}/history` behind the same visibility rules as the
  record itself (a requisition's history follows requisition visibility), and asks `IAuditTrail` for the entries.
  The audit module never decides who may see what.
- **Values as invariant text.** Numbers, dates and enum names are stored culture-free (`1250000.5`, `2027-03-01`,
  `Pending approval`), so history reads the same whatever the server's settings. The page formats them.

## Consequences

- One extra insert per changed entity in an audited aggregate, in the same round trip as the save.
- References to other records (cost centre, supplier) are stored as IDs, so the page shows "Cost centre changed"
  without names. Resolving names at read time is a possible next step.
- Data seeded or changed outside the application (SQL scripts) has no history.
- History is append-only by convention, not by permission; see `docs/revisit.md`.
