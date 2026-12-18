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

## Stock requests have no approval step (Inventory)

A request goes straight to the warehouse. The stock was approved when it was bought, and the warehouse can reject.

**When to revisit:** if departments start asking for expensive or controlled items. Route requests over a value limit through the department manager with the existing approvals module.

## Issued stock isn't charged to the requesting cost centre's budget (Inventory, Finance)

The budget is consumed when the purchase is invoiced, against the cost centre that bought it. A request records the cost centre it's for, but nothing moves between budgets when stock is issued.

**When to revisit:** if a central store buys for everyone and departments should carry their own usage. Post the issue value (at average cost) from the store's cost centre to the requester's.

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

