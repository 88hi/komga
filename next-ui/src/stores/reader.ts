import { useStorage } from '@vueuse/core'
import { defineStore } from 'pinia'
import type { Router } from 'vue-router'
import { bookReaderRoute } from '@/api/links'

export type ReaderOpenBehavior = 'page' | 'modal'

export interface OpenReaderOptions {
  incognito?: boolean
  readListId?: string
  initialPage?: number
}

export const useReaderStore = defineStore('reader', () => {
  const defaultOpenMode = useStorage<ReaderOpenBehavior>(
    'komga-next-reader-open-mode',
    'page',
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
