import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api-client'

// Mirrors the Copilot module's DTOs
export type CopilotStep = { tool: string; description: string }
export type AskReply = { content: string; steps: CopilotStep[]; provider: string; fellBackFrom: string[] }
export type AskQuestionReply = { conversationId: string; title: string; reply: AskReply }
export type CopilotStatus = { configured: boolean; providers: string[] }
export type ConversationSummary = { id: string; title: string; startedAt: string; lastMessageAt: string; questions: number }
export type ConversationMessage = {
  role: 'user' | 'assistant'
  content: string
  steps: CopilotStep[]
  provider: string | null
  fellBackFrom: string[]
  at: string
}
export type Conversation = { id: string; title: string; startedAt: string; messages: ConversationMessage[] }

export const copilotKeys = {
  status: ['copilot', 'status'] as const,
  conversations: ['copilot', 'conversations'] as const,
  conversation: (id: string) => ['copilot', 'conversations', id] as const,
}

export const useCopilotStatus = () =>
  useQuery({ queryKey: copilotKeys.status, queryFn: ({ signal }) => api<CopilotStatus>('/api/copilot/status', { signal }), staleTime: 60_000 })

/** Your conversations, most recent first. */
export const useConversations = () =>
  useQuery({ queryKey: copilotKeys.conversations, queryFn: ({ signal }) => api<ConversationSummary[]>('/api/copilot/conversations', { signal }) })

export const useConversation = (id: string | null) =>
  useQuery({
    queryKey: copilotKeys.conversation(id ?? ''),
    queryFn: ({ signal }) => api<Conversation>(`/api/copilot/conversations/${id}`, { signal }),
    enabled: !!id,
  })

/**
 * Asks a question in a conversation (or starts one). The server keeps the history; on success the answer is
 * added to the cached conversation so it shows at once, and the history list is refreshed.
 */
export function useAsk() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { conversationId: string | null; question: string }) =>
      api<AskQuestionReply>('/api/copilot/ask', { method: 'POST', body }),
    onSuccess: (result, { question }) => {
      const now = new Date().toISOString()
      queryClient.setQueryData<Conversation>(copilotKeys.conversation(result.conversationId), (old) => ({
        id: result.conversationId,
        title: result.title,
        startedAt: old?.startedAt ?? now,
        messages: [
          ...(old?.messages ?? []),
          { role: 'user', content: question, steps: [], provider: null, fellBackFrom: [], at: now },
          { role: 'assistant', content: result.reply.content, steps: result.reply.steps, provider: result.reply.provider, fellBackFrom: result.reply.fellBackFrom, at: now },
        ],
      }))
      queryClient.invalidateQueries({ queryKey: copilotKeys.conversations, exact: true })
    },
  })
}

export function useDeleteConversation() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<void>(`/api/copilot/conversations/${id}`, { method: 'DELETE' }),
    onSuccess: (_, id) => {
      queryClient.removeQueries({ queryKey: copilotKeys.conversation(id) })
      queryClient.invalidateQueries({ queryKey: copilotKeys.conversations, exact: true })
    },
  })
}
