import { useStorage } from '@vueuse/core'
import { defineStore } from 'pinia'
import type { Router } from 'vue-router'
import { bookReaderRoute, bookReaderUrl } from '@/api/links'

export type ReaderOpenBehavior = 'popup' | 'pip' | 'modal' | 'page'

export interface OpenReaderOptions {
  incognito?: boolean
  readListId?: string
  initialPage?: number
}

export interface PopupWindowBounds {
  width: number
  height: number
  left: number
  top: number
}

interface DocumentPiPWindowLike {
  requestWindow(options: {
    width?: number
    height?: number
    disallowReturnToOpener?: boolean
  }): Promise<Window>
}

export const POPUP_BOUNDS_STORAGE_KEY = 'komga-next-popup-bounds-v1'
export const PIP_BOUNDS_STORAGE_KEY = 'komga-next-pip-bounds-v1'

export function isDocumentPiPSupported(): boolean {
  if (typeof window === 'undefined') return false
  try {
    const topWin = (window.top ?? window) as Window & {
      documentPictureInPicture?: DocumentPiPWindowLike
    }
    return typeof topWin?.documentPictureInPicture?.requestWindow === 'function'
  } catch {
    return false
  }
}

export function getSavedPopupBounds(): PopupWindowBounds {
  const availW = typeof window !== 'undefined' ? window.screen?.availWidth || window.innerWidth || 1280 : 1280
  const availH = typeof window !== 'undefined' ? window.screen?.availHeight || window.innerHeight || 860 : 860
  const defaultW = Math.max(420, Math.min(availW - 40, Math.round(availW * 0.88)))
  const defaultH = Math.max(420, Math.min(availH - 40, Math.round(availH * 0.88)))
  const defaultLeft = Math.max(0, Math.round((availW - defaultW) / 2))
  const defaultTop = Math.max(0, Math.round((availH - defaultH) / 2))

  if (typeof window === 'undefined') {
    return { width: defaultW, height: defaultH, left: defaultLeft, top: defaultTop }
  }

  try {
    const raw = window.localStorage.getItem(POPUP_BOUNDS_STORAGE_KEY)
    if (!raw) return { width: defaultW, height: defaultH, left: defaultLeft, top: defaultTop }
    const parsed = JSON.parse(raw) as Partial<PopupWindowBounds>
    const width = Math.max(360, Math.min(availW, Number(parsed.width) || defaultW))
    const height = Math.max(360, Math.min(availH, Number(parsed.height) || defaultH))
    const rawLeft = Number.isFinite(parsed.left) ? Number(parsed.left) : defaultLeft
    const rawTop = Number.isFinite(parsed.top) ? Number(parsed.top) : defaultTop
    const left = Math.max(0, Math.min(Math.max(0, availW - width), rawLeft))
    const top = Math.max(0, Math.min(Math.max(0, availH - height), rawTop))
    return {
      width: Math.round(width),
      height: Math.round(height),
      left: Math.round(left),
      top: Math.round(top),
    }
  } catch {
    return { width: defaultW, height: defaultH, left: defaultLeft, top: defaultTop }
  }
}

export function savePopupBoundsFromWindow(): void {
  if (typeof window === 'undefined') return
  const width = window.innerWidth
  const height = window.innerHeight
  if (width < 280 || height < 280) return

  const bounds: PopupWindowBounds = {
    width: Math.round(width),
    height: Math.round(height),
    left: Math.max(0, Math.round(window.screenX)),
    top: Math.max(0, Math.round(window.screenY)),
  }
  try {
    window.localStorage.setItem(POPUP_BOUNDS_STORAGE_KEY, JSON.stringify(bounds))
  } catch {
    // ignore storage quota errors
  }
}

export function openStandalonePopupWindow(
  bookId: string,
  options: OpenReaderOptions = {},
): Window | null {
  if (typeof window === 'undefined') return null
  const url = bookReaderUrl(
    bookId,
    false,
    Boolean(options.incognito),
    options.readListId,
    true,
    options.initialPage,
  )
  if (!url) return null

  const b = getSavedPopupBounds()
  const features = [
    'popup=yes',
    `width=${b.width}`,
    `height=${b.height}`,
    `left=${b.left}`,
    `top=${b.top}`,
    'resizable=yes',
    'scrollbars=yes',
    'menubar=no',
    'toolbar=no',
    'location=no',
    'status=no',
  ].join(',')

  const popup = window.open(url, 'komgaReaderPopup', features)
  if (popup && !popup.closed) {
    try {
      popup.focus()
    } catch {
      // ignore focus failure
    }
    return popup
  }
  return null
}

function getSavedPipSize(): { width: number; height: number } {
  const availW = typeof window !== 'undefined' ? window.screen?.availWidth || 1280 : 1280
  const availH = typeof window !== 'undefined' ? window.screen?.availHeight || 860 : 860
  const defW = Math.max(420, Math.round(availW * 0.72))
  const defH = Math.max(420, Math.round(availH * 0.76))
  try {
    const raw = window.localStorage.getItem(PIP_BOUNDS_STORAGE_KEY)
    if (!raw) return { width: defW, height: defH }
    const parsed = JSON.parse(raw) as { width?: number; height?: number }
    return {
      width: Math.max(340, Math.min(availW, Number(parsed.width) || defW)),
      height: Math.max(340, Math.min(availH, Number(parsed.height) || defH)),
    }
  } catch {
    return { width: defW, height: defH }
  }
}

export function openPipWindow(
  bookId: string,
  options: OpenReaderOptions = {},
  onFallback?: () => void,
): void {
  if (typeof window === 'undefined') {
    onFallback?.()
    return
  }

  let pipApi: DocumentPiPWindowLike | undefined
  try {
    const topWin = (window.top ?? window) as Window & {
      documentPictureInPicture?: DocumentPiPWindowLike
    }
    pipApi = topWin?.documentPictureInPicture
  } catch {
    pipApi = undefined
  }

  const url = bookReaderUrl(
    bookId,
    false,
    Boolean(options.incognito),
    options.readListId,
    false,
    options.initialPage,
    true,
  )

  if (!pipApi || !url) {
    onFallback?.()
    return
  }

  const size = getSavedPipSize()
  void pipApi
    .requestWindow({
      width: size.width,
      height: size.height,
      disallowReturnToOpener: true,
    })
    .then((pipWin) => {
      pipWin.document.title = 'Komga 阅读器'
      const style = pipWin.document.createElement('style')
      style.textContent =
        'html,body{margin:0;padding:0;width:100%;height:100%;overflow:hidden;background:#000;}'
      pipWin.document.head.appendChild(style)

      const frame = pipWin.document.createElement('iframe')
      frame.src = url
      frame.allowFullscreen = true
      frame.style.cssText = 'width:100%;height:100%;border:0;display:block;'
      pipWin.document.body.appendChild(frame)

      const savePipSize = () => {
        if (pipWin.innerWidth >= 280 && pipWin.innerHeight >= 280) {
          try {
            window.localStorage.setItem(
              PIP_BOUNDS_STORAGE_KEY,
              JSON.stringify({ width: pipWin.innerWidth, height: pipWin.innerHeight }),
            )
          } catch {
            // ignore
          }
        }
      }
      pipWin.addEventListener('resize', savePipSize)
      pipWin.addEventListener('pagehide', savePipSize)
    })
    .catch(() => {
      onFallback?.()
    })
}

export const useReaderStore = defineStore('reader', () => {
  const defaultOpenMode = useStorage<ReaderOpenBehavior>(
    'komga-next-reader-open-mode-v3',
    'popup',
  )

  const isOpen = ref(false)
  const bookId = ref('')
  const incognito = ref(false)
  const readListId = ref<string | undefined>(undefined)
  const initialPage = ref<number | undefined>(undefined)

  function openBook(id: string, options: OpenReaderOptions = {}) {
    if (!id) return
    bookId.value = id
    incognito.value = Boolean(options.incognito)
    readListId.value = options.readListId
    initialPage.value = options.initialPage
    isOpen.value = true
  }

  function launchBook(id: string, router: Router, options: OpenReaderOptions = {}) {
    if (!id) return
    if (defaultOpenMode.value === 'pip') {
      openPipWindow(id, options, () => {
        const popup = openStandalonePopupWindow(id, options)
        if (!popup) openBook(id, options)
      })
      return
    }
    if (defaultOpenMode.value === 'popup') {
      const popup = openStandalonePopupWindow(id, options)
      if (popup) return
      openBook(id, options)
      return
    }
    if (defaultOpenMode.value === 'modal') {
      openBook(id, options)
      return
    }
    void router.push(bookReaderRoute(id, Boolean(options.incognito), options.readListId))
  }

  function close() {
    isOpen.value = false
    initialPage.value = undefined
  }

  return {
    defaultOpenMode,
    isOpen,
    bookId,
    incognito,
    readListId,
    initialPage,
    openBook,
    launchBook,
    close,
  }
})
