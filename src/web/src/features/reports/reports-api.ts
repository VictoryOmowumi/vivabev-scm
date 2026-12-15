import { useQuery } from '@tanstack/react-query'
import { api } from '@/lib/api-client'

// Mirrors SpendReportDto and its parts (VivaBev.Reporting). Money is naira, ex VAT unless noted.
export type ReportHeadline = {
  ordered: number
  ordersIssued: number
  invoiced: number
  paid: number // incl. VAT
  savings: number
  savingsPercent: number | null
  onTimePercent: number | null
  deliveriesMeasured: number
  averageCycleDays: number | null
  cycleSamples: number
  onHoldCount: number
  onHoldValue: number // incl. VAT
  overdueValue: number // incl. VAT
  budget: number
  budgetCommitted: number
  budgetSpent: number
}

export type MonthSpend = { month: string; ordered: number; invoiced: number }
export type SupplierSpend = { supplierId: string | null; name: string; ordered: number; invoiced: number; orders: number; onTime: number; late: number }
export type CategorySpend = { categoryId: string; code: string; name: string; ordered: number; lines: number }
export type CostCentreSpend = {
  costCentreId: string
  code: string
  name: string
  departmentCode: string
  budget: number
  committed: number
  spent: number
  available: number
  ordered: number
}
export type StageTime = { averageDays: number | null; longestDays: number | null; count: number }
export type AgingBucket = { key: 'on-hold' | 'not-due' | 'overdue-30' | 'overdue-60' | 'overdue-older'; label: string; count: number; value: number }

export type SpendReport = {
  fiscalYear: number
  from: string
  to: string
  isYearToDate: boolean
  generatedAt: string
  headline: ReportHeadline
  months: MonthSpend[]
  suppliers: SupplierSpend[]
  categories: CategorySpend[]
  costCentres: CostCentreSpend[]
  cycleTime: { submitToApprove: StageTime; approveToOrder: StageTime; orderToReceipt: StageTime }
  aging: AgingBucket[]
}

export const useSpendReport = (fiscalYear: number) =>
  useQuery({
    queryKey: ['reports', 'spend', fiscalYear],
    queryFn: ({ signal }) => api<SpendReport>(`/api/reports/spend?fiscalYear=${fiscalYear}`, { signal }),
  })
