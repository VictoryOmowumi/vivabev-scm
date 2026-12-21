# Creates or updates every module's schema in the local database.
# Run from anywhere:  ./scripts/migrate.ps1
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$startup = 'src/api/VivaBev.Api.Host'
$contexts = @(
    @('src/api/Modules/Identity/VivaBev.Identity',       'IdentityModuleDbContext'),
    @('src/api/Shared/VivaBev.Numbering',                'NumberingDbContext'),
    @('src/api/Modules/Catalogue/VivaBev.Catalogue',     'CatalogueDbContext'),
    @('src/api/Modules/Suppliers/VivaBev.Suppliers',     'SuppliersDbContext'),
    @('src/api/Modules/Procurement/VivaBev.Procurement', 'ProcurementDbContext'),
    @('src/api/Shared/VivaBev.Approvals',                'ApprovalsDbContext'),
    @('src/api/Modules/Finance/VivaBev.Finance',         'FinanceDbContext'),
    @('src/api/Modules/Inventory/VivaBev.Inventory',     'InventoryDbContext'),
    @('src/api/Modules/Copilot/VivaBev.Copilot',         'CopilotDbContext'),
    @('src/api/Shared/VivaBev.Audit',                    'AuditDbContext'),
    @('src/api/Shared/VivaBev.Notifications',            'NotificationsDbContext')
)

dotnet tool restore
dotnet build $startup
foreach ($c in $contexts) {
    Write-Host "== $($c[1])"
    dotnet ef database update --no-build --project $c[0] --startup-project $startup --context $c[1]
    if ($LASTEXITCODE -ne 0) { throw "Migrating $($c[1]) failed." }
}
Write-Host 'All schemas are up to date.'
