import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '@/lib/api-client'

// Mirrors NotificationDto / NotificationFeedDto
export type NotificationKind = 'ApprovalNeeded' | 'Approved' | 'Rejected' | 'OrderLate'
export type AppNotification = {
  id: string
  kind: NotificationKind | string
  title: string
  body: string | null
  /** A path in the app, e.g. /approvals?item=… */
  link: string
  createdAt: string
  readAt: string | null
}
export type NotificationFeed = { unread: number; items: AppNotification[] }

const feedKey = ['notifications'] as const

/** Checked every minute, and whenever the window gets focus. */
export const useNotifications = () =>
  useQuery({
    queryKey: feedKey,
    queryFn: ({ signal }) => api<NotificationFeed>('/api/notifications', { signal }),
    refetchInterval: 60_000,
    refetchOnWindowFocus: true,
  })

export function useMarkRead() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => api<void>(`/api/notifications/${id}/read`, { method: 'POST' }),
    // Show it read straight away; the next refresh confirms it
    onMutate: (id) => {
      queryClient.setQueryData<NotificationFeed>(feedKey, (feed) =>
        feed && {
          unread: Math.max(0, feed.unread - (feed.items.some((n) => n.id === id && !n.readAt) ? 1 : 0)),
          items: feed.items.map((n) => (n.id === id ? { ...n, readAt: n.readAt ?? new Date().toISOString() } : n)),
        })
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: feedKey }),
  })
}

export function useMarkAllRead() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => api<void>('/api/notifications/read-all', { method: 'POST' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: feedKey }),
  })
}
