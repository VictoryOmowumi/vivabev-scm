# Things to revisit

Known limits we have accepted for now. Each one says why it is fine today and what would make us change it.

## Budget checks are advisory (Finance)

The over-budget flag shown when a requisition is submitted is read without a lock, so two requisitions on the same cost centre submitted at the same moment can both show "within budget" even though together they go over. Commitments themselves are safe: any change to a budget's commitments moves the budget's RowVersion, so two approvals committing against the same budget at the same instant can't both save. The second person is told it changed under them and tries again.

**Why it's fine today:** budgets are soft. Nothing is blocked by the flag, the commitments land on approval, and Finance sees any overspend as a negative Available.

**When to revisit:** if we add hard budgets that block a submit. Run the check and the commit together, against the budget's RowVersion, at the moment of commitment.

## Requisition list loads up to 200 rows (Procurement)

The list returns the newest 200 requisitions for the chosen scope; the browser filters and searches them.

**Why it's fine today:** one department raises far fewer than 200 a year.

**When to revisit:** when the "All" tab gets slow or someone can't find an older requisition. Move status,
search and paging to the API (`?status=&q=&page=`) and keep the URL parameters the page already uses.

## Cancelling an order doesn't notify the supplier (Procurement)

Cancelling or closing an issued order short records the reason and fixes the budget, but nobody tells the supplier. The buyer still has to email them.

**When to revisit:** with notifications. Email the supplier's primary contact a cancellation notice quoting the order number and reason.

## Audit history is kept forever and isn't tamper-proof (Audit)

Suppliers, requisitions, purchase orders, budgets and invoices keep field-by-field history in `audit.audit_entries`, written in the same transaction as the change. Nothing ever deletes it, and anyone with write access to the database could edit it.

**Why it's fine today:** volumes are small and the database is ours alone.

**When to revisit:** with real data or an external audit. Add a retention rule (archive after seven years, say), deny UPDATE and DELETE on the table to the application's login, and consider SQL Server ledger tables. Before bank details are added to suppliers, also require a second person to approve a change to them; the history alone shows a fraud only after the fact.

## Copilot's question limit lives in memory (Copilot)

Conversations are stored per person in the `copilot` schema, but the per-person limit (30 questions in ten minutes) lives in the API process, so it resets on restart and isn't shared between instances. Which tools ran and which provider answered are saved with each answer.

**Why it's fine today:** one API instance.

**When to revisit:** with more than one instance. Move the limit to ASP.NET Core's rate limiter backed by a shared store such as Redis, and consider a retention rule for old conversations.

## Free model tiers may keep prompts (Copilot)

Gemini and Groq's free tiers may log or train on what's sent to them. Copilot sends the question and the lookup results, which include names, amounts and suppliers.

**Why it's fine today:** VivaBev's data is fictional.

**When to revisit:** before real data goes anywhere near it. Use a paid tier with a no-training agreement, or a model hosted inside the company's own network.

## Approval policies are seeded only in development (Approvals)

The approval chains (requisitions, RFQ awards, stock requests) are created by the development seeder. There's no screen to change them, and a new environment starts with none, so the first submission fails with "No approval policy is configured".

**Why it's fine today:** there's one environment, and it's development.

**When to revisit:** before a second environment. Move the default policy into a migration, and add an admin screen for steps and thresholds.

## Notification email assumes one API instance, and nobody can opt out (Notifications)

Emails go out from an outbox (notifications waiting for email) that a background job checks every 20 seconds. With two API instances, both jobs could pick up the same notification and send it twice. People can't choose which notifications they get by email, either.

**Why it's fine today:** one instance, and only four kinds of notification, each worth an email.

**When to revisit:** with a second instance, claim each batch first (`UPDATE … OUTPUT` with `READPAST`), or move sending to a queue. Before more kinds are added, add per-person settings (in the app only, daily digest, or every email).
