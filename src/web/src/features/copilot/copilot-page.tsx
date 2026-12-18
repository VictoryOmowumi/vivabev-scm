import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { HugeiconsIcon } from '@hugeicons/react'
import { Add01Icon, Delete02Icon, SparklesIcon } from '@hugeicons/core-free-icons'
import { Panel } from '@/components/panel'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { useCurrentUser } from '@/features/auth/use-auth'
import type { CurrentUser } from '@/features/auth/auth-api'
import { problemMessage } from '@/lib/api-client'
import { can, Permission } from '@/lib/permissions'
import { cn } from '@/lib/utils'
import { useConversations, useDeleteConversation, type ConversationSummary } from './copilot-api'
import { CopilotThread } from './copilot-thread'

function suggestionsFor(user: CurrentUser) {
  const s: string[] = ['What is waiting for my approval?', 'Where is my latest requisition?']
  if (can(user, Permission.PurchaseOrdersView)) s.push('Which purchase orders are late?')
  if (can(user, Permission.SourcingView)) s.push('Which RFQs are still collecting quotations?')
  if (can(user, Permission.InvoicesView)) s.push('Which invoices are on hold, and why?')
  if (can(user, Permission.ReportsView)) s.push('Who are our top suppliers this year?')
  if (can(user, Permission.BudgetsView) || can(user, Permission.BudgetsViewDepartment)) s.push('Which cost centres are close to their budget?')
  s.push('Draft a justification for 3 laptops for new analysts')
  return s.slice(0, 6)
}

/** /copilot starts a new conversation; /copilot/:conversationId continues one of yours. */
export function CopilotPage() {
  const { data: user } = useCurrentUser()
  const { conversationId = null } = useParams()
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [fresh, setFresh] = useState(0) // bumps to clear the thread for a new conversation
  // A question passed in the link (?q=) is asked once, then dropped from the address
  const [initialQuestion] = useState(() => params.get('q') ?? undefined)
  useEffect(() => {
    if (params.has('q')) setParams({}, { replace: true })
  }, [params, setParams])

  if (!user) return null

  return (
    <div className="flex flex-col gap-5">
      <section className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="flex items-center gap-3 text-[40px] leading-tight font-light tracking-tight">
            <span className="flex size-11 items-center justify-center rounded-full bg-brand text-brand-foreground">
              <HugeiconsIcon icon={SparklesIcon} size={22} strokeWidth={1.5} />
            </span>
            Copilot
          </h1>
          <p className="mt-2 text-[15px] text-muted-foreground">
            Answers from VivaBev data you can see, and drafts you can copy. It reads; it never approves or changes anything.
          </p>
        </div>
        <Button size="pill" variant="outline" onClick={() => { setFresh((n) => n + 1); navigate('/copilot') }}>
          <HugeiconsIcon icon={Add01Icon} strokeWidth={1.5} /> New conversation
        </Button>
      </section>

      <div className="grid items-start gap-5 lg:grid-cols-[280px_minmax(0,1fr)]">
        <History activeId={conversationId} />
        <div className="mx-auto flex w-full max-w-4xl flex-col">
          <CopilotThread
            key={conversationId ?? `new-${fresh}`}
            conversationId={conversationId}
            onStarted={(id) => navigate(`/copilot/${id}`, { replace: true })}
            initialQuestion={conversationId ? undefined : initialQuestion}
            greeting={`Hi ${user.displayName.split(' ')[0]}. Ask about requisitions, orders, suppliers, stock or budgets, or ask for a draft. A few ideas:`}
            suggestions={suggestionsFor(user)}
          />
        </div>
      </div>
    </div>
  )
}

const dayFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short' })
const timeFormat = new Intl.DateTimeFormat('en-GB', { hour: '2-digit', minute: '2-digit' })

function when(iso: string) {
  const d = new Date(/(Z|[+-]\d\d:\d\d)$/.test(iso) ? iso : `${iso}Z`)
  return d.toDateString() === new Date().toDateString() ? timeFormat.format(d) : dayFormat.format(d)
}

/** Your past conversations, newest first. */
function History({ activeId }: { activeId: string | null }) {
  const conversations = useConversations()
  const remove = useDeleteConversation()
  const navigate = useNavigate()
  const [confirming, setConfirming] = useState<string | null>(null)

  const del = (c: ConversationSummary) =>
    remove.mutate(c.id, {
      onSuccess: () => {
        toast('Conversation deleted')
        setConfirming(null)
        if (c.id === activeId) navigate('/copilot')
      },
    })

  return (
    <Panel className="flex max-h-[calc(100vh-180px)] flex-col gap-1 overflow-hidden p-2 max-lg:max-h-64 lg:sticky lg:top-4">
      <h2 className="px-3 pt-2 pb-1 text-xs font-semibold text-muted-foreground">Your conversations</h2>
      <div className="flex flex-col gap-0.5 overflow-y-auto">
        {conversations.isPending && [0, 1, 2].map((k) => <Skeleton key={k} className="mx-1 my-1 h-10 rounded-xl" />)}
        {conversations.isError && <p className="px-3 py-2 text-xs text-destructive">{problemMessage(conversations.error)}</p>}
        {conversations.data?.length === 0 && <p className="px-3 py-2 text-[13px] text-muted-foreground">Nothing yet. Your questions and answers are kept here, visible only to you.</p>}
        {conversations.data?.map((c) => (
          <div key={c.id} className={cn('group flex items-center gap-1 rounded-xl pr-1', c.id === activeId ? 'bg-inverse text-inverse-foreground' : 'hover:bg-accent')}>
            <Link to={`/copilot/${c.id}`} className="min-w-0 flex-1 px-3 py-2">
              <span className="block truncate text-[13px] font-semibold">{c.title}</span>
              <span className={cn('block text-[11px]', c.id === activeId ? 'text-inverse-muted' : 'text-muted-foreground')}>
                {when(c.lastMessageAt)} · {c.questions} question{c.questions === 1 ? '' : 's'}
              </span>
            </Link>
            {confirming === c.id ? (
              <Button size="pill-sm" variant="destructive" disabled={remove.isPending} onClick={() => del(c)} onBlur={() => setConfirming(null)} autoFocus>
                Delete
              </Button>
            ) : (
              <button type="button" aria-label={`Delete "${c.title}"`} onClick={() => setConfirming(c.id)}
                className="grid size-8 flex-none place-items-center rounded-full opacity-0 group-hover:opacity-100 focus-visible:opacity-100 hover:bg-destructive/10 hover:text-destructive">
                <HugeiconsIcon icon={Delete02Icon} size={15} strokeWidth={1.5} />
              </button>
            )}
          </div>
        ))}
      </div>
    </Panel>
  )
}
