import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { Router } from 'vue-router'
import {
  POPUP_BOUNDS_STORAGE_KEY,
  getSavedPopupBounds,
  savePopupBoundsFromWindow,
  useReaderStore,
} from '@/stores/reader'

describe('useReaderStore', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
  })

  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('defaults to external standalone popup window, remembers resized bounds, and supports modal/page fallback', () => {
    const store = useReaderStore()
    const push = vi.fn()
    const mockRouter = { push } as unknown as Router

    expect(store.defaultOpenMode).toBe('popup')

    // Persist custom bounds and verify retrieval
    localStorage.setItem(
      POPUP_BOUNDS_STORAGE_KEY,
      JSON.stringify({ width: 920, height: 740, left: 120, top: 80 }),
    )
    const bounds = getSavedPopupBounds()
    expect(bounds.width).toBe(920)
    expect(bounds.height).toBe(740)

    const fakePopup = { closed: false, focus: vi.fn() } as unknown as Window
    const openSpy = vi.spyOn(window, 'open').mockReturnValue(fakePopup)

    store.launchBook('book-1', mockRouter, { incognito: true, readListId: 'rl-2', initialPage: 4 })
    expect(openSpy).toHaveBeenCalledTimes(1)
    expect(openSpy.mock.calls[0]?.[0]).toContain('/reader/book-1')
    expect(openSpy.mock.calls[0]?.[0]).toContain('popup=1')
    expect(openSpy.mock.calls[0]?.[2]).toContain('width=920')
    expect(openSpy.mock.calls[0]?.[2]).toContain('height=740')
    expect(store.isOpen).toBe(false)

    // Falls back to in-app modal when popup is blocked
    openSpy.mockReturnValue(null)
    store.launchBook('book-2', mockRouter, { initialPage: 2 })
    expect(store.isOpen).toBe(true)
    expect(store.bookId).toBe('book-2')
    store.close()

    // Switch to PiP mode (falls back cleanly when documentPictureInPicture is absent)
    openSpy.mockReturnValue(fakePopup)
    store.defaultOpenMode = 'pip'
    store.launchBook('book-pip', mockRouter)
    expect(openSpy).toHaveBeenCalledTimes(3)

    // Full-page route mode
    store.defaultOpenMode = 'page'
    store.launchBook('book-3', mockRouter)
    expect(push).toHaveBeenCalledTimes(1)
  })

  it('saves current window inner bounds cleanly', () => {
    Object.defineProperty(window, 'innerWidth', { configurable: true, value: 880 })
    Object.defineProperty(window, 'innerHeight', { configurable: true, value: 760 })
    Object.defineProperty(window, 'screenX', { configurable: true, value: 50 })
    Object.defineProperty(window, 'screenY', { configurable: true, value: 40 })

    savePopupBoundsFromWindow()
    const raw = localStorage.getItem(POPUP_BOUNDS_STORAGE_KEY)
    expect(raw).toBeTruthy()
    const parsed = JSON.parse(raw!)
    expect(parsed).toEqual({ width: 880, height: 760, left: 50, top: 40 })
  })
})
