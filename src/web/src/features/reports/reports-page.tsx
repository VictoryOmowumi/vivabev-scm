import { useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { HugeiconsIcon, type IconSvgElement } from '@hugeicons/react'
import {
  AlertCircleIcon, Clock01Icon, DeliveryTruck01Icon, Invoice03Icon, PiggyBankIcon, ShoppingCart01Icon,
} from '@hugeicons/core-free-icons'
import { FieldSelect } from '@/components/field-select'
import { Panel } from '@/components/panel'
import { ErrorState } from '@/components/states/error-state'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { fiscalYearOf, formatDate, formatDateTime, formatNaira, formatNairaShort } from '@/lib/format'
import { cn } from '@/lib/utils'
import { BarList, BudgetUse, Legend, MonthlyBars } from './charts'
import { SERIES } from './series'
import { useSpendReport, type SpendReport, type StageTime } from './reports-api'

/** Procurement and spend for a fiscal year, across requisitions, orders, deliveries, invoices and budgets. */
export function ReportsPage() {
  const [params, setParams] = useSearchParams()
  const current = fiscalYearOf()
  const year = Number(params.get('fy')) || current
  const report = useSpendReport(year)

  return (
    <div className="flex flex-col gap-6">
      <section className="flex flex-wrap items-end justify-between gap-5">
        <div>
          <h1 className="text-[40px] leading-tight font-light tracking-tight">Procurement & spend</h1>
          <p className="mt-2 text-[15px] text-muted-foreground">
            {report.data
              ? `FY${year}: ${formatDate(report.data.from)} to ${formatDate(report.data.to)}${report.data.isYearToDate ? ', year to date' : ''}. Values exclude VAT unless marked.`
              : `FY${year}`}
          </p>
        </div>
        <FieldSelect aria-label="Fiscal year" size="sm" className="w-36" value={String(year)}
          onChange={(v) => setParams(Number(v) === current ? {} : { fy: v }, { replace: true })}
          options={[current, current - 1, current - 2].map((y) => ({ value: String(y), label: `FY${y}` }))} />
      </section>

      {report.isPending && (
        <div className="flex flex-col gap-5" role="status" aria-label="Loading report">
          <div className="grid grid-cols-[repeat(auto-fit,minmax(200px,1fr))] gap-4">{[0, 1, 2, 3, 4, 5].map((k) => <Skeleton key={k} className="h-28 rounded-[24px]" />)}</div>
          <Skeleton className="h-80 rounded-[28px]" />
        </div>
      )}
      {report.isError && <ErrorState error={report.error} what="the report" onRetry={() => report.refetch()} />}
      {report.data && <Report r={report.data} />}
    </div>
  )
}

function Report({ r }: { r: SpendReport }) {
  const h = r.headline
  const [today] = useState(() => new Date())
  const pct = (n: number | null) => (n === null ? '–' : `${n}%`)

  return (
    <>
      <section aria-label="Headline figures" className="grid grid-cols-[repeat(auto-fit,minmax(170px,1fr))] gap-4">
        <Tile icon={ShoppingCart01Icon} label="Ordered" value={formatNairaShort(h.ordered)} to="/purchase-orders"
          note={`${h.ordersIssued} order${h.ordersIssued === 1 ? '' : 's'} issued`} />
        <Tile icon={Invoice03Icon} label="Invoiced" value={formatNairaShort(h.invoiced)} to="/invoices"
          note={`${formatNairaShort(h.paid)} paid incl. VAT`} />
        <Tile icon={PiggyBankIcon} label="Saved against estimates" value={formatNairaShort(h.savings)}
          note={h.savingsPercent === null ? 'No orders yet' : `${h.savingsPercent}% below what requisitions estimated`}
          tone={h.savings < 0 ? 'bad' : undefined} />
        <Tile icon={DeliveryTruck01Icon} label="On-time delivery" value={pct(h.onTimePercent)}
          note={h.deliveriesMeasured ? `of ${h.deliveriesMeasured} due deliver${h.deliveriesMeasured === 1 ? 'y' : 'ies'}` : 'Nothing due yet'} />
        <Tile icon={Clock01Icon} label="Request to order" value={h.averageCycleDays === null ? '–' : `${h.averageCycleDays} d`}
          note={h.cycleSamples ? `average over ${h.cycleSamples} requisition${h.cycleSamples === 1 ? '' : 's'}` : 'No requisitions ordered yet'} />
        <Tile icon={AlertCircleIcon} label="Payables overdue" value={formatNairaShort(h.overdueValue)} to="/invoices"
          note={h.onHoldCount ? `${h.onHoldCount} on hold (${formatNairaShort(h.onHoldValue)})` : 'None on hold'}
          tone={h.overdueValue > 0 ? 'bad' : undefined} />
      </section>

      <Monthly r={r} today={today} />

      <section className="grid grid-cols-[repeat(auto-fit,minmax(min(100%,460px),1fr))] gap-5">
        <Panel className="flex flex-col gap-4 px-6 py-5">
          <Heading title="Suppliers" note="By value ordered. On time counts orders received in full by the expected date." />
          {r.suppliers.length === 0 ? <Empty>No orders this year.</Empty> : (
            <BarList rows={r.suppliers.map((s) => ({
              key: s.supplierId ?? 'other',
              label: s.supplierId ? <Link to={`/suppliers/${s.supplierId}`} className="font-semibold hover:text-brand">{s.name}</Link> : <span className="font-semibold">{s.name}</span>,
              sub: `${s.orders} order${s.orders === 1 ? '' : 's'}${s.onTime + s.late ? ` · ${s.onTime} of ${s.onTime + s.late} on time` : ''}`,
              value: s.ordered,
              display: formatNairaShort(s.ordered),
            }))} />
          )}
        </Panel>
        <Panel className="flex flex-col gap-4 px-6 py-5">
          <Heading title="Categories" note="Value ordered by catalogue category." />
          {r.categories.length === 0 ? <Empty>No orders this year.</Empty> : (
            <BarList rows={r.categories.map((c) => ({
              key: c.categoryId, label: <span className="font-semibold">{c.name}</span>, sub: `${c.code} · ${c.lines} line${c.lines === 1 ? '' : 's'}`,
              value: c.ordered, display: formatNairaShort(c.ordered),
            }))} />
          )}
        </Panel>
      </section>

      <Budgets r={r} />

      <section className="grid grid-cols-[repeat(auto-fit,minmax(min(100%,460px),1fr))] gap-5">
        <Panel className="flex flex-col gap-4 px-6 py-5">
          <Heading title="How long it takes" note="Average days at each stage, for requisitions submitted this year." />
          <ol className="grid grid-cols-3 gap-2">
            <Stage label="Approval" detail="submitted → approved" t={r.cycleTime.submitToApprove} />
            <Stage label="Sourcing" detail="approved → order issued" t={r.cycleTime.approveToOrder} />
            <Stage label="Delivery" detail="order issued → received" t={r.cycleTime.orderToReceipt} />
          </ol>
        </Panel>
        <Panel className="flex flex-col gap-4 px-6 py-5">
          <Heading title="Unpaid invoices" note={`As of ${formatDateTime(r.generatedAt)}, including VAT.`} link={{ to: '/invoices', label: 'Invoices' }} />
          <BarList rows={r.aging.map((a) => ({
            key: a.key,
            label: <span className="font-semibold">{a.label}</span>,
            sub: `${a.count} invoice${a.count === 1 ? '' : 's'}`,
            value: a.value,
            display: formatNairaShort(a.value),
            className: a.key === 'not-due' ? 'bg-series-invoiced' : a.key === 'on-hold' ? 'bg-foreground/40' : 'bg-over-foreground',
          }))} max={Math.max(...r.aging.map((a) => a.value), 1)} />
        </Panel>
      </section>
    </>
  )
}

function Monthly({ r, today }: { r: SpendReport; today: Date }) {
  const [table, setTable] = useState(false)
  const monthName = new Intl.DateTimeFormat('en-GB', { month: 'short', year: 'numeric' })
  return (
    <Panel className="flex flex-col gap-4 px-6 py-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <Heading title="Month by month" note="Orders by the month they were issued; invoices by invoice date." />
        <div className="flex items-center gap-4">
          <Legend items={[SERIES.ordered, SERIES.invoiced]} />
          <Button size="pill-sm" variant="ghost" onClick={() => setTable((t) => !t)}>{table ? 'Show chart' : 'Show table'}</Button>
        </div>
      </div>
      {table ? (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[520px] border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                <th scope="col" className="p-2 font-semibold">Month</th>
                <th scope="col" className="p-2 text-right font-semibold">Ordered</th>
                <th scope="col" className="p-2 text-right font-semibold">Invoiced</th>
              </tr>
            </thead>
            <tbody>
              {r.months.map((m) => (
                <tr key={m.month} className="border-t">
                  <th scope="row" className="p-2 text-left font-normal">{monthName.format(new Date(`${m.month}T00:00:00`))}</th>
                  <td className="p-2 text-right tabular-nums">{formatNaira(m.ordered)}</td>
                  <td className="p-2 text-right tabular-nums">{formatNaira(m.invoiced)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : <MonthlyBars months={r.months} today={today} />}
    </Panel>
  )
}

function Budgets({ r }: { r: SpendReport }) {
  const h = r.headline
  return (
    <Panel className="flex flex-col gap-4 px-6 py-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <Heading title="Budgets" link={{ to: `/budgets?fy=${r.fiscalYear}`, label: 'Budgets' }}
          note={h.budget ? `${formatNaira(h.budgetSpent)} spent and ${formatNaira(h.budgetCommitted)} committed of ${formatNaira(h.budget)}.` : 'No budgets set for this year.'} />
        <Legend items={[{ label: 'Spent', className: 'bg-series-invoiced' }, { label: 'Committed', className: 'bg-series-ordered' }, { label: 'Free', className: 'bg-foreground/[0.07]' }]} />
      </div>
      {r.costCentres.length > 0 && (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[760px] border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                <th scope="col" className="p-2.5 font-semibold">Cost centre</th>
                <th scope="col" className="w-[34%] p-2.5 font-semibold">Use</th>
                <th scope="col" className="p-2.5 text-right font-semibold">Budget</th>
                <th scope="col" className="p-2.5 text-right font-semibold">Spent</th>
                <th scope="col" className="p-2.5 text-right font-semibold">Committed</th>
                <th scope="col" className="p-2.5 text-right font-semibold">Free</th>
              </tr>
            </thead>
            <tbody>
              {r.costCentres.map((c) => {
                const used = c.budget ? Math.round(((c.spent + c.committed) / c.budget) * 100) : null
                return (
                  <tr key={c.costCentreId} className="border-t">
                    <th scope="row" className="p-2.5 text-left font-normal">
                      <span className="font-semibold">{c.code}</span> <span className="text-muted-foreground">{c.name}</span>
                      <span className="block text-xs text-muted-foreground">{c.departmentCode}{c.ordered ? ` · ${formatNairaShort(c.ordered)} ordered this year` : ''}</span>
                    </th>
                    <td className="p-2.5">
                      {c.budget ? (
                        <div className="flex items-center gap-3">
                          <div className="flex-1"><BudgetUse budget={c.budget} spent={c.spent} committed={c.committed} /></div>
                          <span className={cn('w-11 text-right text-xs font-semibold tabular-nums', used! > 100 && 'text-destructive')}>{used}%</span>
                        </div>
                      ) : <span className="text-xs text-muted-foreground">No budget set</span>}
                    </td>
                    <td className="p-2.5 text-right tabular-nums">{formatNairaShort(c.budget)}</td>
                    <td className="p-2.5 text-right tabular-nums">{formatNairaShort(c.spent)}</td>
                    <td className="p-2.5 text-right tabular-nums">{formatNairaShort(c.committed)}</td>
                    <td className={cn('p-2.5 text-right font-semibold tabular-nums', c.available < 0 && 'text-destructive')}>{formatNairaShort(c.available)}</td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </Panel>
  )
}

function Tile({ icon, label, value, note, to, tone }: { icon: IconSvgElement; label: string; value: ReactNode; note: string; to?: string; tone?: 'bad' }) {
  const body = (
    <>
      <span className="flex items-center gap-1.5 text-[13px] text-muted-foreground"><HugeiconsIcon icon={icon} size={15} strokeWidth={1.5} /> {label}</span>
      <span className={cn('mt-2 block font-heading text-[34px] leading-none font-light tabular-nums', tone === 'bad' && 'text-destructive')}>{value}</span>
      <span className="mt-2 block text-xs text-muted-foreground">{note}</span>
    </>
  )
  return (
    <Panel className="px-5 py-4">
      {to ? <Link to={to} className="block hover:[&>span:nth-child(2)]:text-brand">{body}</Link> : body}
    </Panel>
  )
}

function Stage({ label, detail, t }: { label: string; detail: string; t: StageTime }) {
  return (
    <li className="rounded-2xl bg-surface px-4 py-3">
      <span className="block text-[13px] font-semibold">{label}</span>
      <span className="block font-heading text-[28px] leading-tight font-light tabular-nums">{t.averageDays === null ? '–' : `${t.averageDays} d`}</span>
      <span className="block text-xs text-muted-foreground">{detail}</span>
      <span className="mt-1 block text-xs text-muted-foreground">
        {t.count ? `${t.count} measured${t.longestDays !== null ? ` · longest ${t.longestDays} d` : ''}` : 'Nothing measured yet'}
      </span>
    </li>
  )
}

function Heading({ title, note, link }: { title: string; note?: string; link?: { to: string; label: string } }) {
  return (
    <div className="min-w-0">
      <h2 className="flex items-baseline gap-3 text-xl font-normal">
        {title}
        {link && <Link to={link.to} className="text-[13px] font-semibold text-muted-foreground hover:text-brand">{link.label} →</Link>}
      </h2>
      {note && <p className="mt-1 text-sm text-muted-foreground">{note}</p>}
    </div>
  )
}

const Empty = ({ children }: { children: ReactNode }) => <p className="text-sm text-muted-foreground">{children}</p>
