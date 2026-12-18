import { useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { HugeiconsIcon } from '@hugeicons/react'
import { ArrowExpand01Icon, SparklesIcon } from '@hugeicons/core-free-icons'
import { Sheet, SheetContent, SheetDescription, SheetTitle, SheetTrigger } from '@/components/ui/sheet'
import { CopilotThread } from './copilot-thread'

/**
 * "Ask Copilot about this" without leaving the page: opens Copilot in a side panel, asks the question straight
 * away, and lets you follow up there. The conversation is saved to your history like any other.
 */
export function AskCopilot({ question, className, children }: { question: string; className?: string; children: ReactNode }) {
  const [open, setOpen] = useState(false)
  const [session, setSession] = useState(0) // each opening starts a fresh conversation
  const [conversationId, setConversationId] = useState<string | null>(null)

  const onOpenChange = (next: boolean) => {
    if (next) {
      setConversationId(null)
      setSession((n) => n + 1)
    }
    setOpen(next)
  }

  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetTrigger className={className}>{children}</SheetTrigger>
      <SheetContent aria-describedby="copilot-panel-description">
        <header className="flex items-center gap-3 border-b px-5 py-4 pr-16">
          <span className="flex size-9 flex-none items-center justify-center rounded-full bg-brand text-brand-foreground">
            <HugeiconsIcon icon={SparklesIcon} size={18} strokeWidth={1.5} />
          </span>
          <div className="min-w-0 flex-1">
            <SheetTitle className="text-lg font-normal">Copilot</SheetTitle>
            <SheetDescription id="copilot-panel-description" className="text-xs text-muted-foreground">
              Reads what you can see. It never approves or changes anything.
            </SheetDescription>
          </div>
          {conversationId && (
            <Link to={`/copilot/${conversationId}`} className="flex flex-none items-center gap-1.5 rounded-full px-3 py-1.5 text-xs font-semibold hover:bg-accent">
              <HugeiconsIcon icon={ArrowExpand01Icon} size={14} strokeWidth={1.5} /> Open in Copilot
            </Link>
          )}
        </header>
        <div className="flex min-h-0 flex-1 flex-col overflow-y-auto px-4 pt-4 pb-3">
          <CopilotThread key={session} compact conversationId={conversationId} onStarted={setConversationId} initialQuestion={question} />
        </div>
      </SheetContent>
    </Sheet>
  )
}
