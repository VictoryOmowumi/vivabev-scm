import { Link, NavLink, useLocation, useNavigate } from 'react-router'
import { HugeiconsIcon } from '@hugeicons/react'
import { ArrowDown01Icon, DropletIcon, SparklesIcon } from '@hugeicons/core-free-icons'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '@/components/ui/dropdown-menu'
import type { CurrentUser } from '@/features/auth/auth-api'
import { can, canSeeBudgets, Permission } from '@/lib/permissions'
import { cn } from '@/lib/utils'
import { NotificationBell } from '@/features/notifications/notification-bell'
import { ThemeToggle } from './theme-toggle'
import { UserMenu } from './user-menu'

// Links you can't use are hidden rather than shown and refused
const navItems: { to: string; label: string; visible?: (user: CurrentUser) => boolean }[] = [
  { to: '/', label: 'Dashboard' },
  { to: '/requisitions', label: 'Requisitions' },
  { to: '/approvals', label: 'Approvals' },
  { to: '/sourcing', label: 'Sourcing', visible: (u) => can(u, Permission.SourcingView) },
  { to: '/purchase-orders', label: 'Orders', visible: (u) => can(u, Permission.PurchaseOrdersView) },
  { to: '/invoices', label: 'Invoices', visible: (u) => can(u, Permission.InvoicesView) },
  { to: '/warehouse', label: 'Warehouse', visible: (u) => can(u, Permission.InventoryView) },
  { to: '/stock-requests', label: 'Stock', visible: (u) => can(u, Permission.StockRequest) && !can(u, Permission.InventoryView) },
  { to: '/suppliers', label: 'Suppliers', visible: (u) => can(u, Permission.SuppliersView) },
  { to: '/catalogue', label: 'Catalogue' },
  { to: '/budgets', label: 'Budgets', visible: canSeeBudgets },
  { to: '/reports', label: 'Reports', visible: (u) => can(u, Permission.ReportsView) },
]

// When someone can see many pages, these move into a "More" menu first, so the bar stays on one line
const overflowOrder = ['/catalogue', '/suppliers', '/warehouse', '/sourcing']
const maxPills = 8

const pillClass = (active: boolean) =>
  cn('rounded-full px-4 py-2.5 text-sm font-medium transition-colors', active ? 'bg-inverse font-semibold text-inverse-foreground' : 'hover:bg-accent')

export function AppHeader({ user }: { user: CurrentUser }) {
  const { pathname } = useLocation()
  const navigate = useNavigate()
  const visible = navItems.filter((item) => item.visible?.(user) ?? true)
  const more = visible.length > maxPills
    ? overflowOrder.filter((to) => visible.some((i) => i.to === to)).slice(0, visible.length - (maxPills - 1))
    : []
  const primary = visible.filter((i) => !more.includes(i.to))
  const secondary = visible.filter((i) => more.includes(i.to))
  const activeMore = secondary.find((i) => pathname === i.to || pathname.startsWith(`${i.to}/`))

  return (
    <header className="flex flex-wrap items-center justify-between gap-4">
      <Link
        to="/"
        className="flex items-center gap-2.5 rounded-full border-[1.5px] border-foreground px-5 py-2 font-heading text-[22px]"
      >
        <HugeiconsIcon icon={DropletIcon} size={20} strokeWidth={1.5} className="text-brand" />
        VivaBev
      </Link>

      <nav aria-label="Main" className="flex flex-wrap gap-0.5 rounded-full border border-white/90 bg-card p-1.5 backdrop-blur-sm dark:border-white/10">
        {primary.map((item) => (
          <NavLink key={item.to} to={item.to} end={item.to === '/'} className={({ isActive }) => pillClass(isActive)}>
            {item.label}
          </NavLink>
        ))}
        {secondary.length > 0 && (
          <DropdownMenu>
            <DropdownMenuTrigger className={cn(pillClass(!!activeMore), 'flex cursor-pointer items-center gap-1')}>
              {activeMore?.label ?? 'More'} <HugeiconsIcon icon={ArrowDown01Icon} size={16} strokeWidth={1.5} />
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-48">
              {secondary.map((item) => (
                <DropdownMenuItem key={item.to} onSelect={() => navigate(item.to)}
                  className={cn(item === activeMore && 'font-semibold')}>
                  {item.label}
                </DropdownMenuItem>
              ))}
            </DropdownMenuContent>
          </DropdownMenu>
        )}
      </nav>

      <div className="flex items-center gap-2">
        <NavLink
          to="/copilot"
          className="flex h-11 items-center gap-2 rounded-full bg-brand px-4 text-sm font-semibold text-brand-foreground"
        >
          <HugeiconsIcon icon={SparklesIcon} size={18} strokeWidth={1.5} />
          Ask Copilot
        </NavLink>
        <NotificationBell />
        <ThemeToggle />
        <UserMenu user={user} />
      </div>
    </header>
  )
}
