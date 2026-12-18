import { formatDate, formatDateTime } from '@/lib/format'

/** "PaymentTermsDays" -> "Payment terms days" */
export function fieldName(field: string): string {
  const words = field.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/([A-Z])([A-Z][a-z])/g, '$1 $2').toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

/** "PurchaseOrderLine" on a PurchaseOrder -> "line"; "BudgetCommitment" on a Budget -> "commitment". */
export function partName(part: string, entityType: string): string {
  const rest = part.startsWith(entityType) && part.length > entityType.length ? part.slice(entityType.length) : part
  return fieldName(rest).toLowerCase()
}

const numberFormat = new Intl.NumberFormat('en-NG', { maximumFractionDigits: 4 })

/** Values as people read them: dates as dates, big numbers with separators, nothing as "(none)". */
export function display(value: string | null): string {
  if (value === null || value === '') return '(none)'
  if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return formatDate(value)
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$/.test(value)) return formatDateTime(value)
  if (/^-?\d+(\.\d+)?$/.test(value) && value.length < 16) return numberFormat.format(Number(value))
  return value // text as it was typed; the API already writes enum names as words
}

