import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { Router } from 'vue-router'
import { useReaderStore } from '@/stores/reader'

describe('useReaderStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
  })

  it('defaults to floating independent modal window and supports full-page route mode', () => {
    const store = useReaderStore()
    const push = vi.fn()
    const mockRouter = { push } as unknown as Router

    expect(store.defaultOpenMode).toBe('modal')

    // Default launch opens floating resizable modal
    store.launchBook('book-1', mockRouter, { incognito: true, readListId: 'rl-2', initialPage: 4 })
    expect(store.isOpen).toBe(true)
    expect(store.bookId).toBe('book-1')
    expect(store.incognito).toBe(true)
    expect(store.readListId).toBe('rl-2')
    expect(store.initialPage).toBe(4)
    expect(push).not.toHaveBeenCalled()

    store.close()
    expect(store.isOpen).toBe(false)

    // Switch default mode to full-page route
    store.defaultOpenMode = 'page'
    store.launchBook('book-2', mockRouter, { incognito: false })
    expect(push).toHaveBeenCalledTimes(1)
    expect(store.isOpen).toBe(false)
  })
})
