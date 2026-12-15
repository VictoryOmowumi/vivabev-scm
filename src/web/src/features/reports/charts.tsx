import { useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { formatNaira, formatNairaShort } from '@/lib/format'
import { cn } from '@/lib/utils'
import { SERIES } from './series'

// Small, dependency-free charts for the reports page. Colours come from the --series-* tokens in index.css,
// which are validated as a colour-blind-safe pair in both light and dark mode.


export function Legend({ items }: { items: { label: string; className: string }[] }) {
  return (
    <ul className="flex flex-wrap gap-4 text-xs text-muted-foreground" aria-label="Legend">
      {items.map((i) => (
        <li key={i.label} className="flex items-center gap-1.5">
          <span aria-hidden className={cn('size-2.5 rounded-[3px]', i.className)} /> {i.label}
        </li>
      ))}
    </ul>
  )
}

/** Round numbers for a 0-based axis: 4 steps of 1, 2, 2.5 or 5 × 10ⁿ. */
function niceTicks(max: number, steps = 4) {
  if (max <= 0) return [0, 1, 2, 3, 4].map((k) => k * 250_000)
  const raw = max / steps
  const magnitude = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 2.5, 5, 10].map((m) => m * magnitude).find((s) => s >= raw)!
  return Array.from({ length: steps + 1 }, (_, k) => k * step)
}

/** A bar with 4px rounded ends at the top, square on the baseline. */
function topRounded(x: number, y: number, w: number, h: number, r = 4) {
  if (h <= 0) return ''
  const rr = Math.min(r, w / 2, h)
  return `M${x},${y + h}V${y + rr}Q${x},${y} ${x + rr},${y}H${x + w - rr}Q${x + w},${y} ${x + w},${y + rr}V${y + h}Z`
}

const monthName = new Intl.DateTimeFormat('en-GB', { month: 'short' })
const monthYear = new Intl.DateTimeFormat('en-GB', { month: 'long', year: 'numeric' })
const parseMonth = (iso: string) => {
  const [y, m] = iso.split('-').map(Number)
  return new Date(y!, m! - 1, 1)
}

/**
 * Ordered against invoiced, month by month across the fiscal year: paired bars on one naira axis,
 * a hover band per month with both values, and months still to come drawn faint.
 */
export function MonthlyBars({ months, today }: { months: { month: string; ordered: number; invoiced: number }[]; today: Date }) {
  const [hover, setHover] = useState<number | null>(null)
  const [ref, measured] = useWidth<HTMLDivElement>()
  // Drawn at the container's real width, so text stays 11px rather than scaling with the SVG
  const W = Math.max(measured, 320), H = 260, left = 52, right = 8, top = 12, bottom = 28
  const plotW = W - left - right, plotH = H - top - bottom
  const ticks = niceTicks(Math.max(...months.map((m) => Math.max(m.ordered, m.invoiced))))
  const max = ticks[ticks.length - 1]!
  const y = (v: number) => top + plotH - (v / max) * plotH
  const band = plotW / months.length
  const barW = Math.min(18, (band - 14) / 2)
  const thisMonth = new Date(today.getFullYear(), today.getMonth(), 1)

  return (
    <div ref={ref} className="relative">
      <svg width={W} height={H} viewBox={`0 0 ${W} ${H}`} className="block max-w-full" role="img"
        aria-label="Ordered and invoiced value by month" onMouseLeave={() => setHover(null)}>
        {ticks.map((t) => (
          <g key={t}>
            <line x1={left} x2={W - right} y1={y(t)} y2={y(t)} className={t === 0 ? 'stroke-foreground/40' : 'stroke-foreground/10'} strokeWidth={1} />
            <text x={left - 8} y={y(t)} dy="0.32em" textAnchor="end" className="fill-muted-foreground text-[11px]">{formatNairaShort(t)}</text>
          </g>
        ))}
        {months.map((m, k) => {
          const date = parseMonth(m.month)
          const future = date > thisMonth
          const cx = left + band * k + band / 2
          return (
            <g key={m.month} opacity={future ? 0.35 : 1}>
              {hover === k && <rect x={left + band * k + 2} y={top} width={band - 4} height={plotH} rx={8} className="fill-foreground/[0.06]" />}
              <path d={topRounded(cx - barW - 1, y(m.ordered), barW, y(0) - y(m.ordered))} fill={SERIES.ordered.fill} />
              <path d={topRounded(cx + 1, y(m.invoiced), barW, y(0) - y(m.invoiced))} fill={SERIES.invoiced.fill} />
              <text x={cx} y={H - 8} textAnchor="middle" className={cn('text-[11px]', hover === k ? 'fill-foreground font-semibold' : 'fill-muted-foreground')}>
                {band < 34 ? monthName.format(date)[0] : monthName.format(date)}
              </text>
              {/* Hit target: the whole month column, wider than the bars */}
              <rect x={left + band * k} y={top} width={band} height={plotH + bottom} fill="transparent"
                onMouseEnter={() => setHover(k)} onFocus={() => setHover(k)} tabIndex={0}
                aria-label={`${monthYear.format(date)}: ordered ${formatNaira(m.ordered)}, invoiced ${formatNaira(m.invoiced)}`} />
            </g>
          )
        })}
      </svg>
      {hover !== null && (
        <Tooltip leftPercent={((left + band * hover + band / 2) / W) * 100}>
          <div className="mb-1 font-semibold">{monthYear.format(parseMonth(months[hover]!.month))}</div>
          <TooltipRow swatch={SERIES.ordered.className} label="Ordered" value={formatNaira(months[hover]!.ordered)} />
          <TooltipRow swatch={SERIES.invoiced.className} label="Invoiced" value={formatNaira(months[hover]!.invoiced)} />
        </Tooltip>
      )}
    </div>
  )
}

function useWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null)
  const [width, setWidth] = useState(0)
  useLayoutEffect(() => {
    const el = ref.current
    if (!el) return
    const observer = new ResizeObserver(([entry]) => setWidth(Math.floor(entry!.contentRect.width)))
    observer.observe(el)
    return () => observer.disconnect()
  }, [])
  return [ref, width] as const
}

function Tooltip({ leftPercent, children }: { leftPercent: number; children: ReactNode }) {
  return (
    <div role="status" className="pointer-events-none absolute top-0 z-10 min-w-44 -translate-x-1/2 rounded-xl border bg-popover px-3 py-2 text-xs text-popover-foreground shadow-md"
      style={{ left: `clamp(90px, ${leftPercent}%, calc(100% - 90px))` }}>
      {children}
    </div>
  )
}

function TooltipRow({ swatch, label, value }: { swatch: string; label: string; value: string }) {
  return (
    <div className="flex items-center gap-2">
      <span aria-hidden className={cn('size-2 rounded-[2px]', swatch)} />
      <span className="text-muted-foreground">{label}</span>
      <span className="ml-auto font-semibold tabular-nums">{value}</span>
    </div>
  )
}

export type BarRow = { key: string; label: ReactNode; sub?: ReactNode; value: number; display: ReactNode; className?: string }

/** Ranked horizontal bars, each labelled with its value: for one measure across many names. */
export function BarList({ rows, max }: { rows: BarRow[]; max?: number }) {
  const top = max ?? Math.max(...rows.map((r) => r.value), 1)
  return (
    <ul className="flex flex-col gap-3">
      {rows.map((r) => (
        <li key={r.key} className="grid grid-cols-[minmax(0,1fr)_auto] items-baseline gap-x-3 gap-y-1 text-sm">
          <span className="min-w-0 truncate">{r.label}{r.sub && <span className="ml-2 text-xs text-muted-foreground">{r.sub}</span>}</span>
          <span className="text-right font-semibold tabular-nums">{r.display}</span>
          <span className="col-span-2 h-2 overflow-hidden rounded-full bg-foreground/[0.07]">
            <span className={cn('block h-full rounded-full', r.className ?? SERIES.ordered.className)}
              style={{ width: `${Math.max((r.value / top) * 100, r.value > 0 ? 1.5 : 0)}%` }} />
          </span>
        </li>
      ))}
    </ul>
  )
}

/** Budget use as one bar: spent, then committed, then what's left as the track. Over budget shows past the end. */
export function BudgetUse({ budget, spent, committed }: { budget: number; spent: number; committed: number }) {
  const scale = Math.max(budget, spent + committed, 1)
  const pct = (n: number) => `${(Math.max(n, 0) / scale) * 100}%`
  const over = spent + committed > budget
  return (
    <div className="flex h-2.5 gap-0.5 overflow-hidden rounded-full bg-foreground/[0.07]"
      title={`${formatNaira(spent)} spent, ${formatNaira(committed)} committed of ${formatNaira(budget)}`}>
      {spent > 0 && <span className="h-full rounded-l-full bg-series-invoiced" style={{ width: pct(spent) }} />}
      {committed > 0 && <span className={cn('h-full bg-series-ordered', spent <= 0 && 'rounded-l-full', over && 'rounded-r-full')} style={{ width: pct(committed) }} />}
    </div>
  )
}
