import { useState, type ReactNode } from 'react'
import { toast } from 'sonner'
import { HugeiconsIcon } from '@hugeicons/react'
import { Copy01Icon, PencilEdit02Icon } from '@hugeicons/core-free-icons'
import { Button } from '@/components/ui/button'

// A small, safe Markdown renderer for Copilot's answers: paragraphs, lists, simple tables, **bold**, `code`,
// and fenced blocks. A block fenced as ```draft becomes a card with a Copy button. No HTML is ever injected.

type Block =
  | { kind: 'p'; text: string }
  | { kind: 'ul' | 'ol'; items: string[] }
  | { kind: 'table'; head: string[]; rows: string[][] }
  | { kind: 'code'; lang: string; text: string }

function parse(source: string): Block[] {
  const lines = source.replace(/\r\n/g, '\n').split('\n')
  const blocks: Block[] = []
  let i = 0
  const cells = (row: string) => row.trim().replace(/^\||\|$/g, '').split('|').map((c) => c.trim())

  while (i < lines.length) {
    const line = lines[i]!
    const fence = line.match(/^\s*```\s*([\w-]*)\s*$/)
    if (fence) {
      const body: string[] = []
      i++
      while (i < lines.length && !/^\s*```\s*$/.test(lines[i]!)) body.push(lines[i++]!)
      i++ // closing fence
      blocks.push({ kind: 'code', lang: fence[1]!.toLowerCase(), text: body.join('\n').trim() })
      continue
    }
    if (/^\s*\|.*\|\s*$/.test(line) && /^\s*\|?\s*:?-{2,}/.test(lines[i + 1] ?? '')) {
      const head = cells(line)
      i += 2
      const rows: string[][] = []
      while (i < lines.length && /^\s*\|.*\|\s*$/.test(lines[i]!)) rows.push(cells(lines[i++]!))
      blocks.push({ kind: 'table', head, rows })
      continue
    }
    const bullet = /^\s*[-*•]\s+/, numbered = /^\s*\d+[.)]\s+/
    if (bullet.test(line) || numbered.test(line)) {
      const kind = bullet.test(line) ? 'ul' : 'ol'
      const re = kind === 'ul' ? bullet : numbered
      const items: string[] = []
      while (i < lines.length && re.test(lines[i]!)) items.push(lines[i++]!.replace(re, ''))
      blocks.push({ kind, items })
      continue
    }
    if (line.trim() === '') { i++; continue }
    const para: string[] = []
    while (i < lines.length && lines[i]!.trim() !== '' && !/^\s*(```|[-*•]\s|\d+[.)]\s|\|)/.test(lines[i]!)) para.push(lines[i++]!)
    if (para.length === 0) para.push(lines[i++]!)
    blocks.push({ kind: 'p', text: para.join('\n').replace(/^#+\s*/, '') })
  }
  return blocks
}

/** **bold**, *italic* and `code`, as React nodes. */
function inline(text: string): ReactNode[] {
  const out: ReactNode[] = []
  const re = /(\*\*[^*]+\*\*|`[^`]+`|\*[^*\s][^*]*\*)/g
  let last = 0, m: RegExpExecArray | null, k = 0
  while ((m = re.exec(text))) {
    if (m.index > last) out.push(text.slice(last, m.index))
    const t = m[0]
    if (t.startsWith('**')) out.push(<strong key={k++} className="font-semibold">{t.slice(2, -2)}</strong>)
    else if (t.startsWith('`')) out.push(<code key={k++} className="rounded bg-foreground/[0.06] px-1 py-0.5 text-[0.92em]">{t.slice(1, -1)}</code>)
    else out.push(<em key={k++}>{t.slice(1, -1)}</em>)
    last = m.index + t.length
  }
  if (last < text.length) out.push(text.slice(last))
  return out
}

export function Markdown({ source }: { source: string }) {
  return (
    <div className="flex flex-col gap-3 text-[15px] leading-relaxed">
      {parse(source).map((b, k) => {
        switch (b.kind) {
          case 'p':
            return <p key={k} className="whitespace-pre-line">{inline(b.text)}</p>
          case 'ul':
            return <ul key={k} className="flex list-disc flex-col gap-1 pl-5">{b.items.map((t, j) => <li key={j}>{inline(t)}</li>)}</ul>
          case 'ol':
            return <ol key={k} className="flex list-decimal flex-col gap-1 pl-5">{b.items.map((t, j) => <li key={j}>{inline(t)}</li>)}</ol>
          case 'table':
            return (
              <div key={k} className="overflow-x-auto">
                <table className="w-full border-collapse text-sm">
                  <thead>
                    <tr className="text-left text-xs text-muted-foreground">{b.head.map((h, j) => <th key={j} scope="col" className="border-b p-2 font-semibold">{inline(h)}</th>)}</tr>
                  </thead>
                  <tbody>
                    {b.rows.map((r, j) => <tr key={j} className="border-b last:border-0">{r.map((c, n) => <td key={n} className="p-2 align-top">{inline(c)}</td>)}</tr>)}
                  </tbody>
                </table>
              </div>
            )
          case 'code':
            return b.lang === 'draft' ? <Draft key={k} text={b.text} /> : (
              <pre key={k} className="overflow-x-auto rounded-xl bg-foreground/[0.05] p-3 text-[13px]"><code>{b.text}</code></pre>
            )
        }
      })}
    </div>
  )
}

/** Text Copilot wrote for the person to send: shown as a card they can copy. */
function Draft({ text }: { text: string }) {
  const [copied, setCopied] = useState(false)
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(text)
      setCopied(true)
      toast('Draft copied')
      setTimeout(() => setCopied(false), 2000)
    } catch {
      toast('Couldn\'t copy; select the text instead')
    }
  }
  return (
    <figure className="flex flex-col gap-2 rounded-2xl border border-brand/30 bg-surface p-4">
      <figcaption className="flex items-center justify-between gap-3">
        <span className="flex items-center gap-1.5 text-xs font-bold text-brand"><HugeiconsIcon icon={PencilEdit02Icon} size={14} strokeWidth={1.5} /> Draft</span>
        <Button type="button" size="pill-sm" variant="outline" onClick={copy}>
          <HugeiconsIcon icon={Copy01Icon} size={14} strokeWidth={1.5} /> {copied ? 'Copied' : 'Copy'}
        </Button>
      </figcaption>
      <p className="whitespace-pre-wrap text-[15px] leading-relaxed">{text}</p>
    </figure>
  )
}
