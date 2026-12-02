import { ApiBaseUrl } from '@/api/base'
import type { RouteLocationRaw } from 'vue-router'

export function bookReaderUrl(
  bookId: string | undefined,
  _epub: boolean,
  incognito: boolean = false,
  readListId?: string,
): string | undefined {
  if (bookId) {
    let url = `${ApiBaseUrl.noSlash}/book/${bookId}/read?incognito=${incognito}`
    if (readListId) url += `&context=READLIST&contextId=${readListId}`
    return url
  }
  return undefined
}

export function bookReaderRoute(
  bookId: string,
  incognito: boolean = false,
  readListId?: string,
): RouteLocationRaw {
  return {
    path: `/book/${bookId}/read`,
    query: {
      ...(incognito ? { incognito: 'true' } : {}),
      ...(readListId ? { context: 'READLIST', contextId: readListId } : {}),
    },
  }
}

export function oauth2LoginUrl(registrationId: string | undefined): string | undefined {
  if (registrationId) return `${ApiBaseUrl.noSlash}/oauth2/authorization/${registrationId}`
}
