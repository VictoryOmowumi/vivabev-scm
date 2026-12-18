import { useQuery } from '@tanstack/react-query'
import { api } from '@/lib/api-client'

// Mirrors AuditFieldDto / AuditRecordDto
export type AuditField = { field: string; from: string | null; to: string | null }
export type AuditRecord = {
  id: string
  at: string
  userId: string | null
  userName: string
  action: 'Created' | 'Updated' | 'Removed'
  part: string | null
  partLabel: string | null
  changes: AuditField[]
}

/** A record's history, e.g. `/api/suppliers/{id}/history`. Fetched fresh each time it's opened. */
export const useHistory = (path: string, enabled: boolean) =>
  useQuery({
    queryKey: ['history', path],
    queryFn: ({ signal }) => api<AuditRecord[]>(path, { signal }),
    enabled,
    staleTime: 0,
  })
