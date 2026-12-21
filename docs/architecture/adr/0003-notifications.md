# ADR 0003: Notifications in the app and by email

**Status:** accepted, December 2026

## Context

People had to open Approvals to find out something was waiting for them, and had no way to hear that their own
request was approved or rejected. Buyers found late orders only by looking. Email is where most people will notice,
but a request that approves a requisition must not fail, or wait, because a mail server is slow.

## Decision

- **One `notifications` table is both the bell and the email outbox.** `INotifier.NotifyAsync` adds a row on the
  request's shared connection. Raised inside an approval's transaction, the notification is kept only if the
  decision is.
- **Email is sent afterwards, by a background job** (`EmailDispatcher`) that picks up waiting rows every 20 seconds,
  sends them and marks them sent. A failed send is retried up to three times. Nothing in a request waits on SMTP.
- **Three ways to send**, chosen in configuration: write to the log (default), save `.eml` files to a folder
  (development, so the emails can be opened and checked), or real SMTP with credentials in user-secrets.
- **What raises one today:** the next approver's turn (whatever the document), the final approval or rejection (to
  the requester, with the reason), and purchase orders past their expected delivery (to the buyer, once per
  expected date, from an hourly job in Procurement).
- **Links, not content.** A notification carries a path in the app. Opening it goes through the page's normal
  permission checks, and emails hold no more than a title and a line.

## Consequences

- The outbox assumes one API instance; see `docs/revisit.md`.
- No per-person settings yet: everything that's raised is also emailed.
- The bell checks every minute rather than being pushed. That's simple and cheap at this scale. SignalR would make it
  instant if that ever matters.
