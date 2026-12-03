<template>
  <ComicReader
    :book-id="bookId"
    :incognito="incognito"
    :read-list-id="readListId"
    @close="closeReader"
  />
</template>

<script lang="ts" setup>
const route = useRoute()
const router = useRouter()

const bookId = computed(() => (route.params as { id: string }).id)
const incognito = computed(() => route.query.incognito === 'true')
const readListId = computed(() =>
  route.query.context === 'READLIST' && typeof route.query.contextId === 'string'
    ? route.query.contextId
    : undefined,
)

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
</script>

<route lang="yaml">
meta:
  layout: single
  requiresRole: USER
</route>
