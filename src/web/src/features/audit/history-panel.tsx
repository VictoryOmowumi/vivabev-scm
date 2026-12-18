import { useState } from 'react'
import { HugeiconsIcon } from '@hugeicons/react'
import { ArrowDown01Icon, Clock01Icon } from '@hugeicons/core-free-icons'
import { Panel } from '@/components/panel'
import { Skeleton } from '@/components/ui/skeleton'
import { problemMessage } from '@/lib/api-client'
import { formatDateTime } from '@/lib/format'
import { cn } from '@/lib/utils'
import { useHistory, type AuditField, type AuditRecord } from './audit-api'
import { display, fieldName, partName } from './history-format'

type Props = {
  /** The history endpoint, e.g. `/api/suppliers/${id}/history`. */
  path: string
  /** The record's type as the API names it ("Supplier", "PurchaseOrder"), so its parts read as "line", "contact". */
  entityType: string
  className?: string
}

/** Who changed what on this record, newest first. Collapsed until opened, so it costs nothing on the way past. */
export function HistoryPanel({ path, entityType, className }: Props) {
  const [open, setOpen] = useState(false)

  return (
    <Panel className={cn('flex flex-col px-6 py-4 print:hidden', className)}>
      <button type="button" onClick={() => setOpen((o) => !o)} aria-expanded={open}
        className="flex items-center gap-2 py-1 text-left text-lg font-normal">
        <HugeiconsIcon icon={Clock01Icon} size={18} strokeWidth={1.5} className="text-muted-foreground" />
        History
        <span className="ml-1 text-[13px] text-muted-foreground">Who changed what, and when</span>
        <HugeiconsIcon icon={ArrowDown01Icon} size={18} strokeWidth={1.5}
          className={cn('ml-auto text-muted-foreground transition-transform', open && 'rotate-180')} />
      </button>
      {open && <HistoryBody path={path} entityType={entityType} />}
    </Panel>
  )
}

function HistoryBody({ path, entityType }: { path: string; entityType: string }) {
  const history = useHistory(path, true)

  if (history.isPending)
    return <div className="mt-3 flex flex-col gap-2">{[0, 1, 2].map((k) => <Skeleton key={k} className="h-12 rounded-2xl" />)}</div>
  if (history.isError)
    return <p role="alert" className="mt-3 text-[13px] text-destructive">{problemMessage(history.error)}</p>
  if (history.data.length === 0)
    return <p className="mt-3 text-[13px] text-muted-foreground">No changes recorded yet. Changes made from now on will appear here.</p>

  return (
    <ol className="mt-3 flex flex-col">
      {groupBySave(history.data).map((save) => (
        <li key={save[0]!.id} className="relative border-l border-border pb-4 pl-5 last:pb-1">
          <span className="absolute top-1.5 -left-[5px] size-2.5 rounded-full bg-brand" aria-hidden />
          <p className="text-[13px]">
            <span className="font-semibold">{save[0]!.userName}</span>
            <span className="text-muted-foreground"> · {formatDateTime(save[0]!.at)}</span>
          </p>
          <ul className="mt-1 flex flex-col gap-1">
            {save.map((r) => <Change key={r.id} record={r} entityType={entityType} />)}
          </ul>
        </li>
      ))}
    </ol>
  )
}

function Change({ record, entityType }: { record: AuditRecord; entityType: string }) {
  const part = record.part ? partName(record.part, entityType) : null
  const label = record.partLabel ? ` ${record.partLabel}` : ''

  if (!part) {
    if (record.action === 'Created') return <li className="text-[13px] text-muted-foreground">Created this record</li>
    if (record.action === 'Removed') return <li className="text-[13px] text-muted-foreground">Deleted this record</li>
    return <>{record.changes.map((c) => <FieldLine key={c.field} change={c} />)}</>
  }

  if (record.action === 'Updated')
    return (
      <li className="text-[13px]">
        <span className="text-muted-foreground">Changed {part}{label}:</span>
        <ul className="mt-0.5 flex flex-col gap-0.5 pl-3">{record.changes.map((c) => <FieldLine key={c.field} change={c} />)}</ul>
      </li>
    )

  const summary = record.changes
    .filter((c) => !isId(record.action === 'Created' ? c.to : c.from))
    .slice(0, 4)
    .map((c) => `${fieldName(c.field)} ${display(record.action === 'Created' ? c.to : c.from)}`)
    .join(' · ')
  return (
    <li className="text-[13px]">
      <span className="text-muted-foreground">{record.action === 'Created' ? 'Added' : 'Removed'} {part}{label}</span>
      {summary && <span className="block truncate text-xs text-muted-foreground/80" title={summary}>{summary}</span>}
    </li>
  )
}

function FieldLine({ change }: { change: AuditField }) {
  const ids = isId(change.from) || isId(change.to)
  return (
    <li className="text-[13px]">
      <span className="text-muted-foreground">{fieldName(change.field)}</span>
      {ids ? (
        <span className="text-muted-foreground"> changed</span>
      ) : change.from === null ? (
        <> set to <span className="font-semibold">{display(change.to)}</span></>
      ) : change.to === null ? (
        <span className="text-muted-foreground"> cleared (was {display(change.from)})</span>
      ) : (
        <>
          {': '}
          <span className="text-muted-foreground line-through decoration-muted-foreground/50">{display(change.from)}</span>
          {' → '}
          <span className="font-semibold">{display(change.to)}</span>
        </>
      )}
    </li>
  )
}

/** Records saved together (same person, same moment) read as one entry. */
function groupBySave(records: AuditRecord[]): AuditRecord[][] {
  const groups: AuditRecord[][] = []
  for (const r of records) {
    const last = groups.at(-1)?.[0]
    if (last && last.userId === r.userId && last.at.slice(0, 19) === r.at.slice(0, 19)) groups.at(-1)!.push(r)
    else groups.push([r])
  }
  return groups
}

function isId(value: string | null): boolean {
  return !!value && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)
}
