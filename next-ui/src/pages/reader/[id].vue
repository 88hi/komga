<template>
  <ComicReader
    :book-id="bookId"
    :incognito="incognito"
    :read-list-id="readListId"
    :initial-page="initialPage"
    :is-popup="isPopupWindow"
    @close="closeReader"
    @switch-to-modal="switchToModal"
    @book-loaded="onBookLoaded"
  />
</template>

<script lang="ts" setup>
import { useDebounceFn } from '@vueuse/core'
import ComicReader from '@/components/reader/ComicReader.vue'
import type { BookDto } from '@/generated/openapi'
import { savePopupBoundsFromWindow, useReaderStore } from '@/stores/reader'

const route = useRoute()
const router = useRouter()
const readerStore = useReaderStore()

const bookId = computed(() => (route.params as { id: string }).id)
const incognito = computed(() => route.query.incognito === 'true')
const readListId = computed(() =>
  route.query.context === 'READLIST' && typeof route.query.contextId === 'string'
    ? route.query.contextId
    : undefined,
)
const initialPage = computed(() => {
  const raw = Number(route.query.page)
  return Number.isFinite(raw) && raw > 0 ? Math.floor(raw) : undefined
})
const isPipWindow = computed(() => route.query.pip === '1')
const isPopupWindow = computed(
  () =>
    route.query.popup === '1' ||
    isPipWindow.value ||
    (typeof window !== 'undefined' && window.opener !== null && window.name === 'komgaReaderPopup'),
)

let canPersistBounds = false

function persistBoundsIfPopup() {
  if (!isPopupWindow.value || isPipWindow.value || !canPersistBounds) return
  savePopupBoundsFromWindow()
}

const persistBoundsDebounced = useDebounceFn(persistBoundsIfPopup, 180)
const onWindowResize = () => {
  void persistBoundsDebounced()
}

function onBookLoaded(book: BookDto) {
  const title = book.oneshot ? book.metadata.title : `${book.seriesTitle} — ${book.metadata.title}`
  document.title = `${title} - Komga`
  if (isPipWindow.value) {
    try {
      if (window.parent && window.parent !== window) {
        window.parent.document.title = document.title
      }
    } catch {
      // ignore cross-context
    }
  }
}

function closeReader() {
  persistBoundsIfPopup()
  if (document.fullscreenElement) {
    void document.exitFullscreen?.()
  }
  if (isPipWindow.value) {
    try {
      if (window.parent && window.parent !== window) {
        window.parent.close()
        return
      }
    } catch {
      // fallback
    }
  }
  if (isPopupWindow.value) {
    window.close()
    if (!window.closed) {
      if (window.history.length > 1) router.back()
      else void router.push({ name: '/book/[id]', params: { id: bookId.value } })
    }
    return
  }
  if (window.history.length > 1) {
    router.back()
  } else {
    void router.push({ name: '/book/[id]', params: { id: bookId.value } })
  }
}

async function switchToModal(page: number) {
  const id = bookId.value
  const inc = incognito.value
  const rl = readListId.value
  if (document.fullscreenElement) {
    void document.exitFullscreen?.()
  }
  if (window.history.length > 1) {
    router.back()
  } else {
    await router.push({ name: '/book/[id]', params: { id } })
  }
  readerStore.openBook(id, { incognito: inc, readListId: rl, initialPage: page })
}

let readyTimer: ReturnType<typeof setTimeout> | null = null
let positionTimer: ReturnType<typeof setInterval> | null = null

onMounted(() => {
  readyTimer = setTimeout(() => {
    canPersistBounds = true
  }, 350)
  window.addEventListener('resize', onWindowResize)
  window.addEventListener('beforeunload', persistBoundsIfPopup)
  window.addEventListener('pagehide', persistBoundsIfPopup)
  positionTimer = setInterval(persistBoundsIfPopup, 1500)
})

onUnmounted(() => {
  persistBoundsIfPopup()
  if (readyTimer) clearTimeout(readyTimer)
  if (positionTimer) clearInterval(positionTimer)
  window.removeEventListener('resize', onWindowResize)
  window.removeEventListener('beforeunload', persistBoundsIfPopup)
  window.removeEventListener('pagehide', persistBoundsIfPopup)
})
</script>

<route lang="yaml">
meta:
  layout: single
  requiresRole: USER
</route>
