# ADR 0001: Concurrency inside aggregates and on stock

**Status:** accepted, December 2026

## Context

Every aggregate root has a SQL Server `rowversion`, and EF Core checks it on update. SQL Server only moves a row's
`rowversion` when that row is updated, though. Many commands change only an aggregate's children: recording a
quotation on an RFQ, committing against a budget, issuing a line of a stock request. Those inserted or updated child
rows left the root untouched, so two people changing the same aggregate at the same moment could both pass the
domain's checks ("one live quotation per supplier", "one open commitment per document") and both save.

Stock is different. It isn't an aggregate with a root row: on-hand is the sum of an item's movements at a site. An
issue reads that sum, checks it covers the quantity, then adds a negative movement. Two issues of the last units
could both read the same on-hand figure.

## Decision

1. **Any change inside an aggregate updates its root.** `AggregateVersions.Touch`, called from the auditing
   interceptor before every save, finds the root of every added, changed or removed child (following the links a
   parent navigates or owns) and marks the root's `UpdatedAt` as changed. EF then updates the root with
   `WHERE RowVersion = @original`. The second of two overlapping saves fails with `DbUpdateConcurrencyException`,
   which the API returns as 409 "Changed by someone else; reload and try again". This is in shared infrastructure,
   so every module and every future aggregate gets it without doing anything.
2. **Stock changes that depend on on-hand hold an application lock per site and item.** Issuing and posting a count
   run inside `StockLedger.RunLockedAsync`, which takes `sp_getapplock` locks (in item order, so callers can't
   deadlock) for the rest of the transaction, then reads on-hand and writes the movements. A caller that waits more
   than 10 seconds gets a 409 asking them to try again.

## Consequences

- A save that touches children now also writes one root row. That's negligible at our volumes.
- Two genuinely simultaneous changes to one aggregate now give one person a 409 where before both silently
  succeeded. That's the point, but the screens should keep showing the API's message and let people retry.
- Receipts aren't locked: they only add stock, so they can't take it below zero. A count posted at the same moment
  as a receipt can still see the on-hand figure from just before the receipt; the next count corrects it.
- If stock volumes grow, a balance row per site and item with a `CHECK (on_hand >= 0)` would replace the locks and
  make reads cheaper. The lock keeps the schema unchanged for now.
