import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it } from 'vitest'
import { useReaderStore } from '@/stores/reader'

describe('useReaderStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
  })

  it('opens and closes floating reader state cleanly', () => {
    const store = useReaderStore()
    expect(store.isOpen).toBe(false)
    expect(store.bookId).toBe('')

    store.openBook('book-123', { incognito: true, readListId: 'rl-9' })
    expect(store.isOpen).toBe(true)
    expect(store.bookId).toBe('book-123')
    expect(store.incognito).toBe(true)
    expect(store.readListId).toBe('rl-9')

    store.close()
    expect(store.isOpen).toBe(false)
  })
})
