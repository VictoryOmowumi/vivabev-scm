#!/usr/bin/env bash
# Creates or updates every module's schema in the local database.
# Run from anywhere:  ./scripts/migrate.sh
set -euo pipefail
cd "$(dirname "$0")/.."

startup=src/api/VivaBev.Api.Host
contexts=(
  "src/api/Modules/Identity/VivaBev.Identity IdentityModuleDbContext"
  "src/api/Shared/VivaBev.Numbering NumberingDbContext"
  "src/api/Modules/Catalogue/VivaBev.Catalogue CatalogueDbContext"
  "src/api/Modules/Suppliers/VivaBev.Suppliers SuppliersDbContext"
  "src/api/Modules/Procurement/VivaBev.Procurement ProcurementDbContext"
  "src/api/Shared/VivaBev.Approvals ApprovalsDbContext"
  "src/api/Modules/Finance/VivaBev.Finance FinanceDbContext"
  "src/api/Modules/Inventory/VivaBev.Inventory InventoryDbContext"
  "src/api/Modules/Copilot/VivaBev.Copilot CopilotDbContext"
  "src/api/Shared/VivaBev.Audit AuditDbContext"
  "src/api/Shared/VivaBev.Notifications NotificationsDbContext"
)

dotnet tool restore
dotnet build "$startup"
for entry in "${contexts[@]}"; do
  read -r project context <<<"$entry"
  echo "== $context"
  dotnet ef database update --no-build --project "$project" --startup-project "$startup" --context "$context"
done
echo "All schemas are up to date."
