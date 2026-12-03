<template>
  <ComicReader
    :book-id="bookId"
    :incognito="incognito"
    :read-list-id="readListId"
    :initial-page="initialPage"
    @close="closeReader"
    @switch-to-modal="switchToModal"
  />
</template>

<script lang="ts" setup>
import ComicReader from '@/components/reader/ComicReader.vue'
import { useReaderStore } from '@/stores/reader'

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

function closeReader() {
  if (document.fullscreenElement) {
    void document.exitFullscreen?.()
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
</script>

<route lang="yaml">
meta:
  layout: single
  requiresRole: USER
</route>
