import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type { Router } from 'vue-router'
import { useReaderStore } from '@/stores/reader'

describe('useReaderStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
  })

  it('defaults to standalone full-page launch and supports switching to floating modal', () => {
    const store = useReaderStore()
    const push = vi.fn()
    const mockRouter = { push } as unknown as Router

    expect(store.defaultOpenMode).toBe('page')

    // Default launch routes to /reader/:id full page
    store.launchBook('book-1', mockRouter, { incognito: true, readListId: 'rl-2' })
    expect(push).toHaveBeenCalledTimes(1)
    expect(store.isOpen).toBe(false)

    // Switch default mode to floating modal
    store.defaultOpenMode = 'modal'
    store.launchBook('book-2', mockRouter, { incognito: false, initialPage: 5 })
    expect(store.isOpen).toBe(true)
    expect(store.bookId).toBe('book-2')
    expect(store.initialPage).toBe(5)

    store.close()
    expect(store.isOpen).toBe(false)
  })
})
