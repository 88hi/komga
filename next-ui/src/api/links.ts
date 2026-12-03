import { ApiBaseUrl } from '@/api/base'
import type { RouteLocationRaw } from 'vue-router'

export function bookReaderUrl(
  bookId: string | undefined,
  _epub: boolean,
  incognito: boolean = false,
  readListId?: string,
  popup: boolean = false,
  page?: number,
  pip: boolean = false,
): string | undefined {
  if (bookId) {
    let url = `${ApiBaseUrl.noSlash}/reader/${bookId}?incognito=${incognito}`
    if (popup) url += '&popup=1'
    if (pip) url += '&pip=1'
    if (page && page > 1) url += `&page=${Math.floor(page)}`
    if (readListId) url += `&context=READLIST&contextId=${encodeURIComponent(readListId)}`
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
    path: `/reader/${bookId}`,
    query: {
      ...(incognito ? { incognito: 'true' } : {}),
      ...(readListId ? { context: 'READLIST', contextId: readListId } : {}),
    },
  }
}

export function oauth2LoginUrl(registrationId: string | undefined): string | undefined {
  if (registrationId) return `${ApiBaseUrl.noSlash}/oauth2/authorization/${registrationId}`
}
