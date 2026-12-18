import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
import { HugeiconsIcon } from '@hugeicons/react'
import { ArrowUp02Icon, Search01Icon } from '@hugeicons/core-free-icons'
import { Panel } from '@/components/panel'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { problemMessage } from '@/lib/api-client'
import { cn } from '@/lib/utils'
import { useAsk, useConversation, useCopilotStatus, type ConversationMessage } from './copilot-api'
import { Markdown } from './markdown'

type Props = {
  /** The conversation to show and continue; null starts a new one with the first question. */
  conversationId: string | null
  /** Called once the first question of a new conversation is answered, with its id. */
  onStarted?: (conversationId: string) => void
  /** Asked straight away when the thread opens (e.g. from "Ask Copilot about REQ-…"). */
  initialQuestion?: string
  /** Shown as buttons while the conversation is empty. */
  suggestions?: string[]
  greeting?: string
  compact?: boolean
}

/** A Copilot conversation: the messages so far and a box to ask the next question. Used on the page and in the side panel. */
export function CopilotThread({ conversationId, onStarted, initialQuestion, suggestions = [], greeting, compact }: Props) {
  const status = useCopilotStatus()
  const conversation = useConversation(conversationId)
  const ask = useAsk()
  const [draft, setDraft] = useState('')
  const [pending, setPending] = useState<string | null>(null) // the question being answered, shown straight away
  const endRef = useRef<HTMLDivElement>(null)
  const askedInitial = useRef(false)

  const messages = conversation.data?.messages ?? []
  const notConfigured = status.data?.configured === false

  const send = (question: string) => {
    const text = question.trim()
    if (!text || ask.isPending) return
    setPending(text)
    setDraft('')
    ask.mutate({ conversationId, question: text }, {
      onSuccess: (result) => {
        setPending(null)
        if (!conversationId) onStarted?.(result.conversationId)
      },
    })
  }

  useEffect(() => {
    if (!initialQuestion || askedInitial.current || status.data?.configured !== true) return
    askedInitial.current = true
    send(initialQuestion)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [initialQuestion, status.data?.configured])

  useEffect(() => {
    endRef.current?.scrollIntoView({ behavior: 'smooth', block: 'end' })
  }, [messages.length, pending])

  const onKey = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
      e.preventDefault()
      send(draft)
    }
  }
  const submit = (e: FormEvent) => {
    e.preventDefault()
    send(draft)
  }

  const empty = messages.length === 0 && !pending

  return (
    <div className={cn('flex min-h-0 flex-1 flex-col', compact ? 'gap-3' : 'gap-5')}>
      <div className={cn('flex flex-col', compact ? 'gap-3' : 'gap-5')} aria-live="polite">
        {notConfigured && (
          <Panel className="flex flex-col gap-2 px-5 py-4 text-sm">
            <h2 className="text-lg font-normal">Copilot isn't set up yet</h2>
            <p className="text-muted-foreground">It needs an API key for at least one model provider (Gemini, then Groq as the fallback) in the API's user-secrets. See the README.</p>
          </Panel>
        )}

        {conversationId && conversation.isPending && <Skeleton className="h-32 rounded-[24px]" />}

        {empty && !notConfigured && !(conversationId && conversation.isPending) && (greeting || suggestions.length > 0) && (
          <Panel className="flex flex-col gap-3 px-5 py-4">
            {greeting && <p className="text-[15px]">{greeting}</p>}
            {suggestions.length > 0 && (
              <div className="flex flex-wrap gap-2">
                {suggestions.map((s) => (
                  <button key={s} type="button" onClick={() => send(s)} disabled={ask.isPending}
                    className="rounded-full border border-input px-3.5 py-2 text-left text-[13px] hover:border-brand hover:text-brand">
                    {s}
                  </button>
                ))}
              </div>
            )}
          </Panel>
        )}

        {messages.map((m, k) => <Message key={k} m={m} compact={compact} />)}
        {pending && <UserBubble text={pending} />}

        {ask.isPending && (
          <Panel className="flex items-center gap-3 px-5 py-4 text-sm text-muted-foreground" role="status">
            <span className="flex gap-1" aria-hidden>
              {[0, 1, 2].map((d) => <span key={d} className="size-1.5 animate-bounce rounded-full bg-brand" style={{ animationDelay: `${d * 120}ms` }} />)}
            </span>
            Looking it up…
          </Panel>
        )}

        {ask.error && !ask.isPending && (
          <div role="alert" className="flex flex-wrap items-center justify-between gap-3 rounded-2xl bg-destructive/10 px-4 py-3 text-[13px] text-destructive">
            <span>{problemMessage(ask.error)}</span>
            {pending && <Button size="pill-sm" variant="outline" onClick={() => send(pending)}>Try again</Button>}
          </div>
        )}
        <div ref={endRef} />
      </div>

      <form onSubmit={submit} className={cn('sticky bottom-0 z-10 mt-auto', !compact && 'bottom-4')}>
        <Panel className="flex items-end gap-2 bg-surface p-2 pl-5 shadow-lg">
          <label htmlFor={compact ? 'copilot-panel-input' : 'copilot-input'} className="sr-only">Ask Copilot</label>
          <textarea id={compact ? 'copilot-panel-input' : 'copilot-input'} rows={1} value={draft} maxLength={4000} autoFocus={!compact}
            onChange={(e) => setDraft(e.target.value)} onKeyDown={onKey} disabled={notConfigured}
            placeholder={notConfigured ? 'Copilot needs an API key first' : empty ? 'Ask about a requisition, an order, a supplier, a budget… or ask for a draft' : 'Ask a follow-up'}
            className="field-sizing-content max-h-48 min-h-11 flex-1 resize-none bg-transparent py-2.5 text-[15px] outline-none placeholder:text-muted-foreground" />
          <button type="submit" aria-label="Send" disabled={!draft.trim() || ask.isPending || notConfigured}
            className={cn('flex size-11 flex-none items-center justify-center rounded-full bg-brand text-brand-foreground transition-opacity',
              (!draft.trim() || ask.isPending || notConfigured) && 'opacity-40')}>
            <HugeiconsIcon icon={ArrowUp02Icon} size={20} strokeWidth={1.8} />
          </button>
        </Panel>
        {!compact && <p className="mt-1.5 text-center text-[11px] text-muted-foreground">Enter to send · Shift+Enter for a new line · Copilot can be wrong</p>}
      </form>
    </div>
  )
}

function UserBubble({ text }: { text: string }) {
  return (
    <div className="ml-auto max-w-[85%] rounded-[22px] rounded-br-md bg-inverse px-4 py-3 text-[15px] whitespace-pre-wrap text-inverse-foreground">{text}</div>
  )
}

function Message({ m, compact }: { m: ConversationMessage; compact?: boolean }) {
  if (m.role === 'user') return <UserBubble text={m.content} />
  return (
    <Panel className={cn('flex max-w-full flex-col gap-3', compact ? 'px-4 py-3' : 'px-5 py-4')}>
      {m.steps.length > 0 && (
        <ul className="flex flex-wrap gap-1.5" aria-label="What Copilot looked up">
          {m.steps.map((s, j) => (
            <li key={j} className="flex items-center gap-1 rounded-full bg-foreground/[0.05] px-2.5 py-1 text-xs text-muted-foreground">
              <HugeiconsIcon icon={Search01Icon} size={12} strokeWidth={1.5} /> {s.description}
            </li>
          ))}
        </ul>
      )}
      <Markdown source={m.content} />
      {m.provider && (
        <p className="text-[11px] text-muted-foreground">
          Answered by {m.provider}{m.fellBackFrom.length ? ` (${m.fellBackFrom.join(', ')})` : ''}. Check figures before relying on them.
        </p>
      )}
    </Panel>
  )
}
