import { defineStore } from 'pinia'

export interface OpenReaderOptions {
  incognito?: boolean
  readListId?: string
}

export const useReaderStore = defineStore('reader', () => {
  const isOpen = ref(false)
  const bookId = ref('')
  const incognito = ref(false)
  const readListId = ref<string | undefined>(undefined)

  function openBook(id: string, options: OpenReaderOptions = {}) {
    if (!id) return
    bookId.value = id
    incognito.value = Boolean(options.incognito)
    readListId.value = options.readListId
    isOpen.value = true
  }

  function close() {
    isOpen.value = false
  }

  return {
    isOpen,
    bookId,
    incognito,
    readListId,
    openBook,
    close,
  }
})
