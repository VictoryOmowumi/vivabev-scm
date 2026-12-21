import { useNavigate } from 'react-router'
import { HugeiconsIcon } from '@hugeicons/react'
import {
  Alert02Icon, CancelCircleIcon, CheckmarkCircle02Icon, Notification03Icon, TaskDone01Icon,
} from '@hugeicons/core-free-icons'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { formatDateTime } from '@/lib/format'
import { cn } from '@/lib/utils'
import { useMarkAllRead, useMarkRead, useNotifications, type AppNotification } from './notifications-api'

const icons: Record<string, { icon: typeof Alert02Icon; className: string }> = {
  ApprovalNeeded: { icon: TaskDone01Icon, className: 'text-brand' },
  Approved: { icon: CheckmarkCircle02Icon, className: 'text-brand' },
  Rejected: { icon: CancelCircleIcon, className: 'text-destructive' },
  OrderLate: { icon: Alert02Icon, className: 'text-pending-foreground' },
}

/** The bell in the header: what needs you, and what happened to what you asked for. */
export function NotificationBell() {
  const feed = useNotifications()
  const markRead = useMarkRead()
  const markAll = useMarkAllRead()
  const navigate = useNavigate()

  const unread = feed.data?.unread ?? 0
  const items = feed.data?.items ?? []

  const open = (n: AppNotification) => {
    if (!n.readAt) markRead.mutate(n.id)
    navigate(n.link)
  }

  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="outline" size="icon" className="relative size-11 rounded-full bg-card"
          aria-label={unread ? `Notifications, ${unread} unread` : 'Notifications'}>
          <HugeiconsIcon icon={Notification03Icon} size={20} strokeWidth={1.5} />
          {unread > 0 && (
            <span aria-hidden
              className="absolute -top-0.5 -right-0.5 flex h-5 min-w-5 items-center justify-center rounded-full bg-destructive px-1 text-[11px] font-bold text-white">
              {unread > 99 ? '99+' : unread}
            </span>
          )}
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-[380px] max-w-[calc(100vw-2rem)] p-0">
        <DropdownMenuLabel className="flex items-center justify-between px-4 py-3">
          <span className="text-base font-normal">Notifications</span>
          {unread > 0 && (
            <button type="button" onClick={(e) => { e.preventDefault(); markAll.mutate() }}
              className="text-xs font-semibold text-muted-foreground hover:text-brand">
              Mark all as read
            </button>
          )}
        </DropdownMenuLabel>
        <DropdownMenuSeparator className="m-0" />
        <div className="max-h-[420px] overflow-y-auto py-1">
          {feed.isError && <p className="px-4 py-6 text-center text-sm text-muted-foreground">Couldn't load notifications.</p>}
          {feed.isSuccess && items.length === 0 && (
            <p className="px-4 py-8 text-center text-sm text-muted-foreground">
              Nothing yet. Approvals waiting for you, and decisions on what you asked for, show up here.
            </p>
          )}
          {items.map((n) => {
            const kind = icons[n.kind] ?? icons.ApprovalNeeded!
            return (
              <DropdownMenuItem key={n.id} onSelect={() => open(n)}
                className={cn('mx-1 flex items-start gap-3 rounded-xl px-3 py-2.5', !n.readAt && 'bg-accent/60')}>
                <HugeiconsIcon icon={kind.icon} size={18} strokeWidth={1.5} className={cn('mt-0.5 flex-none', kind.className)} />
                <span className="min-w-0 flex-1">
                  <span className={cn('block text-[13px] leading-snug', !n.readAt && 'font-semibold')}>{n.title}</span>
                  {n.body && <span className="mt-0.5 line-clamp-2 block text-xs text-muted-foreground">{n.body}</span>}
                  <span className="mt-1 block text-[11px] text-muted-foreground">{formatDateTime(n.createdAt)}</span>
                </span>
                {!n.readAt && <span aria-label="Unread" className="mt-1.5 size-2 flex-none rounded-full bg-brand" />}
              </DropdownMenuItem>
            )
          })}
        </div>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
