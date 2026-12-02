<template>
  <div
    ref="readerRootRef"
    class="komga-reader"
    :style="{ backgroundColor: settings.background }"
    tabindex="0"
    @keydown="onKeyDown"
  >
    <!-- Top Toolbar -->
    <v-slide-y-transition>
      <v-toolbar
        v-if="showToolbars"
        density="compact"
        elevation="4"
        class="komga-reader-toolbar komga-reader-toolbar--top"
      >
        <v-btn
          icon="i-mdi:arrow-left"
          variant="text"
          @click="closeReader"
        />

        <v-toolbar-title class="text-body-large font-weight-medium">
          <span v-if="book">
            <template v-if="!book.oneshot">{{ book.seriesTitle }} — </template>
            {{ book.metadata.title }}
          </span>
        </v-toolbar-title>

        <v-chip
          v-if="pages.length > 0"
          size="small"
          variant="tonal"
          class="me-2"
        >
          {{ currentPage }} / {{ pages.length }}
        </v-chip>

        <v-icon
          v-if="incognito"
          icon="i-mdi:incognito"
          class="me-2"
        />

        <v-btn
          :icon="isFullscreen ? 'i-mdi:fullscreen-exit' : 'i-mdi:fullscreen'"
          variant="text"
          @click="toggleFullscreen"
        />

        <v-btn
          icon="i-mdi:view-grid"
          variant="text"
          @click="showExplorer = !showExplorer"
        />

        <v-btn
          icon="i-mdi:cog"
          variant="text"
          @click="showSettings = !showSettings"
        />
      </v-toolbar>
    </v-slide-y-transition>

    <!-- Loading / Error States -->
    <div
      v-if="isLoading"
      class="komga-reader-center"
    >
      <v-progress-circular
        indeterminate
        color="primary"
        size="48"
      />
    </div>

    <div
      v-else-if="loadError"
      class="komga-reader-center text-white pa-6 text-center"
    >
      <v-icon
        icon="i-mdi:alert-circle-outline"
        size="48"
        color="error"
        class="mb-3"
      />
      <div class="text-title-medium mb-4">
        {{
          $formatMessage({
            description: 'Reader error loading book pages',
            defaultMessage: 'Unable to load comic pages', id: '3srysx',
          })
        }}
      </div>
      <v-btn
        color="primary"
        @click="closeReader"
      >
        {{
          $formatMessage({
            description: 'Reader back button',
            defaultMessage: 'Back', id: '383yW9',
          })
        }}
      </v-btn>
    </div>

    <!-- Continuous Vertical / Webtoon Mode -->
    <div
      v-else-if="settings.mode === 'webtoon'"
      ref="webtoonScrollerRef"
      class="komga-reader-webtoon"
      @click="showToolbars = !showToolbars"
    >
      <div
        v-for="p in pages"
        :key="p.number"
        :data-page-number="p.number"
        class="komga-reader-webtoon-page"
      >
        <img
          :src="bookPageUrl(bookId, p.number)"
          :alt="`Page ${p.number}`"
          loading="lazy"
          :class="webtoonImageClass"
        />
      </div>

      <div class="d-flex justify-center ga-4 py-8">
        <v-btn
          v-if="prevBook"
          prepend-icon="i-mdi:chevron-left"
          variant="tonal"
          @click.stop="openSiblingBook(prevBook.id)"
        >
          {{
            $formatMessage({
              description: 'Reader previous book button',
              defaultMessage: 'Previous Book', id: 'ROjpXq',
            })
          }}
        </v-btn>
        <v-btn
          v-if="nextBook"
          append-icon="i-mdi:chevron-right"
          color="primary"
          @click.stop="openSiblingBook(nextBook.id)"
        >
          {{
            $formatMessage({
              description: 'Reader next book button',
              defaultMessage: 'Next Book', id: 'aOD6ao',
            })
          }}
        </v-btn>
      </div>
    </div>

    <!-- Paged Mode (Single / Double) -->
    <div
      v-else
      class="komga-reader-stage"
      @click="onStageClick"
    >
      <div
        class="komga-reader-spread"
        :class="{ 'komga-reader-spread--rtl': settings.direction === 'rtl' }"
      >
        <img
          v-for="pNum in displayedPageNumbers"
          :key="`${bookId}-${pNum}`"
          :src="bookPageUrl(bookId, pNum)"
          :alt="`Page ${pNum}`"
          :class="pagedImageClass"
          draggable="false"
        />
      </div>
    </div>

    <!-- Bottom Toolbar -->
    <v-slide-y-reverse-transition>
      <v-toolbar
        v-if="showToolbars && pages.length > 0"
        density="compact"
        elevation="4"
        class="komga-reader-toolbar komga-reader-toolbar--bottom px-2"
      >
        <v-btn
          icon="i-mdi:skip-previous"
          variant="text"
          :disabled="!prevBook"
          :title="prevBook?.metadata.title"
          @click="prevBook && openSiblingBook(prevBook.id)"
        />
        <v-btn
          icon="i-mdi:page-first"
          variant="text"
          :disabled="currentPage <= 1"
          @click="goToPage(1)"
        />

        <span class="text-body-small mx-2">{{ currentPage }}</span>

        <v-slider
          :model-value="currentPage"
          :min="1"
          :max="pages.length"
          :step="1"
          hide-details
          density="compact"
          color="primary"
          class="mx-2 flex-grow-1"
          @update:model-value="(val: number) => goToPage(val)"
        />

        <span class="text-body-small mx-2">{{ pages.length }}</span>

        <v-btn
          icon="i-mdi:page-last"
          variant="text"
          :disabled="currentPage >= pages.length"
          @click="goToPage(pages.length)"
        />
        <v-btn
          icon="i-mdi:skip-next"
          variant="text"
          :disabled="!nextBook"
          :title="nextBook?.metadata.title"
          @click="nextBook && openSiblingBook(nextBook.id)"
        />
      </v-toolbar>
    </v-slide-y-reverse-transition>

    <!-- Page Explorer Drawer -->
    <v-navigation-drawer
      v-model="showExplorer"
      location="right"
      temporary
      width="340"
    >
      <v-toolbar density="compact">
        <v-toolbar-title class="text-body-large">
          {{
            $formatMessage({
              description: 'Reader page explorer title',
              defaultMessage: 'Pages', id: 'Pq6dH6',
            })
          }}
        </v-toolbar-title>
        <v-btn
          icon="i-mdi:close"
          variant="text"
          @click="showExplorer = false"
        />
      </v-toolbar>

      <v-container fluid>
        <v-row dense>
          <v-col
            v-for="p in pages"
            :key="p.number"
            cols="4"
          >
            <v-card
              :border="p.number === currentPage ? 'md primary' : undefined"
              class="cursor-pointer"
              @click="
                () => {
                  goToPage(p.number)
                  showExplorer = false
                }
              "
            >
              <v-img
                :src="bookPageThumbnailUrl(bookId, p.number)"
                aspect-ratio="0.7"
                cover
              />
              <div class="text-center text-body-small py-1">{{ p.number }}</div>
            </v-card>
          </v-col>
        </v-row>
      </v-container>
    </v-navigation-drawer>

    <!-- Settings Drawer -->
    <v-navigation-drawer
      v-model="showSettings"
      location="right"
      temporary
      width="320"
    >
      <v-toolbar density="compact">
        <v-toolbar-title class="text-body-large">
          {{
            $formatMessage({
              description: 'Reader settings drawer title',
              defaultMessage: 'Reader Settings', id: '2OkSWi',
            })
          }}
        </v-toolbar-title>
        <v-btn
          icon="i-mdi:close"
          variant="text"
          @click="showSettings = false"
        />
      </v-toolbar>

      <v-list density="compact">
        <v-list-subheader>
          {{
            $formatMessage({
              description: 'Reader setting: layout mode',
              defaultMessage: 'Page Layout', id: 'lmJT1V',
            })
          }}
        </v-list-subheader>
        <v-list-item>
          <v-btn-toggle
            v-model="settings.mode"
            mandatory
            color="primary"
            density="compact"
            class="w-100"
          >
            <v-btn
              value="single"
              class="flex-1-1"
            >
              {{
                $formatMessage({
                  description: 'Reader mode: single page',
                  defaultMessage: 'Single', id: 'qg4eAd',
                })
              }}
            </v-btn>
            <v-btn
              value="double"
              class="flex-1-1"
            >
              {{
                $formatMessage({
                  description: 'Reader mode: double page',
                  defaultMessage: 'Double', id: 'CXalqf',
                })
              }}
            </v-btn>
            <v-btn
              value="webtoon"
              class="flex-1-1"
            >
              {{
                $formatMessage({
                  description: 'Reader mode: vertical scroll',
                  defaultMessage: 'Scroll', id: 'jwQvYa',
                })
              }}
            </v-btn>
          </v-btn-toggle>
        </v-list-item>

        <v-list-item v-if="settings.mode === 'double'">
          <v-switch
            v-model="settings.doublePageSpreadOffset"
            color="primary"
            density="compact"
            hide-details
            :label="
              $formatMessage({
                description: 'Reader setting: single cover page in double page mode',
                defaultMessage: 'Single cover page', id: 'Rk5KDW',
              })
            "
          />
        </v-list-item>

        <v-list-subheader v-if="settings.mode !== 'webtoon'">
          {{
            $formatMessage({
              description: 'Reader setting: reading direction',
              defaultMessage: 'Reading Direction', id: 'eGRPG2',
            })
          }}
        </v-list-subheader>
        <v-list-item v-if="settings.mode !== 'webtoon'">
          <v-btn-toggle
            v-model="settings.direction"
            mandatory
            color="primary"
            density="compact"
            class="w-100"
          >
            <v-btn
              value="ltr"
              class="flex-1-1"
            >
              LTR →
            </v-btn>
            <v-btn
              value="rtl"
              class="flex-1-1"
            >
              ← RTL
            </v-btn>
          </v-btn-toggle>
        </v-list-item>

        <v-list-subheader>
          {{
            $formatMessage({
              description: 'Reader setting: image scaling',
              defaultMessage: 'Image Fit', id: 'Od24Bu',
            })
          }}
        </v-list-subheader>
        <v-list-item>
          <v-select
            v-model="settings.fit"
            density="compact"
            hide-details
            variant="outlined"
            :items="fitOptions"
          />
        </v-list-item>

        <v-list-subheader>
          {{
            $formatMessage({
              description: 'Reader setting: background color',
              defaultMessage: 'Background', id: 'vyOVEg',
            })
          }}
        </v-list-subheader>
        <v-list-item>
          <v-btn-toggle
            v-model="settings.background"
            mandatory
            color="primary"
            density="compact"
            class="w-100"
          >
            <v-btn
              value="#000000"
              class="flex-1-1"
            >
              Black
            </v-btn>
            <v-btn
              value="#1e1e1e"
              class="flex-1-1"
            >
              Dark
            </v-btn>
            <v-btn
              value="#ffffff"
              class="flex-1-1"
            >
              White
            </v-btn>
          </v-btn-toggle>
        </v-list-item>
      </v-list>
    </v-navigation-drawer>
  </div>
</template>

<script lang="ts" setup>
import { useDebounceFn, useStorage } from '@vueuse/core'
import { useIntl } from 'vue-intl'
import { bookPageThumbnailUrl, bookPageUrl } from '@/api/images'
import { bookReaderRoute } from '@/api/links'
import { clearBook } from '@/colada/cache'
import {
  type BookDto,
  type PageDto,
  komgaGetBookById,
  komgaGetBookPages,
  komgaGetBookSiblingNext,
  komgaGetBookSiblingNextInReadList,
  komgaGetBookSiblingPrevious,
  komgaGetBookSiblingPreviousInReadList,
  komgaGetSeriesById,
  komgaMarkBookReadProgress,
} from '@/generated/openapi'

type ReaderMode = 'single' | 'double' | 'webtoon'
type ReaderDirection = 'ltr' | 'rtl'
type ReaderFit = 'screen' | 'width' | 'height' | 'original'

const route = useRoute()
const router = useRouter()
const intl = useIntl()

const bookId = computed(() => (route.params as { id: string }).id)
const incognito = computed(() => route.query.incognito === 'true')
const readListId = computed(() =>
  route.query.context === 'READLIST' && typeof route.query.contextId === 'string'
    ? route.query.contextId
    : undefined,
)

const settings = useStorage('komga-next-reader-settings', {
  mode: 'single' as ReaderMode,
  direction: 'ltr' as ReaderDirection,
  fit: 'screen' as ReaderFit,
  doublePageSpreadOffset: true,
  background: '#000000',
})

const fitOptions = computed(() => [
  {
    value: 'screen',
    title: intl.formatMessage({ description: 'Reader fit: screen', defaultMessage: 'Fit Screen', id: 'MUI5p+' }),
  },
  {
    value: 'width',
    title: intl.formatMessage({ description: 'Reader fit: width', defaultMessage: 'Fit Width', id: 'PhRB4b' }),
  },
  {
    value: 'height',
    title: intl.formatMessage({ description: 'Reader fit: height', defaultMessage: 'Fit Height', id: 'ndqoQ7' }),
  },
  {
    value: 'original',
    title: intl.formatMessage({ description: 'Reader fit: original', defaultMessage: 'Original', id: '5y6fgs' }),
  },
])

const readerRootRef = ref<HTMLElement | null>(null)
const webtoonScrollerRef = ref<HTMLElement | null>(null)

const isLoading = ref(true)
const loadError = ref(false)
const book = ref<BookDto | null>(null)
const pages = ref<PageDto[]>([])
const prevBook = ref<BookDto | null>(null)
const nextBook = ref<BookDto | null>(null)

const currentPage = ref(1)
const showToolbars = ref(false)
const showExplorer = ref(false)
const showSettings = ref(false)
const isFullscreen = ref(false)

function isLandscape(pageNum: number): boolean {
  const p = pages.value[pageNum - 1]
  if (!p?.width || !p?.height) return false
  return p.width > p.height
}

const displayedPageNumbers = computed<number[]>(() => {
  if (pages.value.length === 0) return []
  if (settings.value.mode !== 'double') return [currentPage.value]

  const p1 = currentPage.value
  if (p1 === 1 && settings.value.doublePageSpreadOffset) return [1]
  if (isLandscape(p1)) return [p1]

  const p2 = p1 + 1
  if (p2 <= pages.value.length && !isLandscape(p2)) {
    return [p1, p2]
  }
  return [p1]
})

const pagedImageClass = computed(() => `komga-reader-img komga-reader-img--${settings.value.fit}`)
const webtoonImageClass = computed(() =>
  settings.value.fit === 'original' ? 'komga-reader-webtoon-img--original' : 'komga-reader-webtoon-img',
)

const saveProgressDebounced = useDebounceFn((id: string, page: number, total: number) => {
  if (incognito.value || total <= 0) return
  void komgaMarkBookReadProgress({
    path: { bookId: id },
    body: { page, completed: page >= total },
  }).catch(() => {})
}, 350)

function goToPage(pageNum: number) {
  if (pages.value.length === 0) return
  const clamped = Math.max(1, Math.min(pages.value.length, pageNum))

  // Align page index cleanly when in double-page mode
  let target = clamped
  if (settings.value.mode === 'double' && settings.value.doublePageSpreadOffset && target > 1) {
    if (target % 2 === 1 && !isLandscape(target) && !isLandscape(target - 1)) {
      target = target - 1
    }
  }

  currentPage.value = target
  void saveProgressDebounced(bookId.value, target, pages.value.length)

  if (settings.value.mode === 'webtoon') {
    const el = webtoonScrollerRef.value?.querySelector(`[data-page-number="${target}"]`)
    el?.scrollIntoView({ behavior: 'auto' })
  }
}

function nextStep() {
  if (pages.value.length === 0) return
  const step = displayedPageNumbers.value.length
  const next = currentPage.value + step
  if (next <= pages.value.length) {
    goToPage(next)
  } else if (nextBook.value) {
    openSiblingBook(nextBook.value.id)
  }
}

function prevStep() {
  if (pages.value.length === 0) return
  if (currentPage.value <= 1) {
    if (prevBook.value) openSiblingBook(prevBook.value.id)
    return
  }

  if (settings.value.mode === 'double') {
    const candidate = Math.max(1, currentPage.value - 2)
    if (settings.value.doublePageSpreadOffset && currentPage.value === 2) {
      goToPage(1)
    } else if (isLandscape(currentPage.value - 1)) {
      goToPage(currentPage.value - 1)
    } else {
      goToPage(candidate)
    }
  } else {
    goToPage(currentPage.value - 1)
  }
}

function onStageClick(e: MouseEvent) {
  const rect = (e.currentTarget as HTMLElement).getBoundingClientRect()
  const ratio = (e.clientX - rect.left) / rect.width

  if (ratio < 0.3) {
    if (settings.value.direction === 'rtl') nextStep()
    else prevStep()
  } else if (ratio > 0.7) {
    if (settings.value.direction === 'rtl') prevStep()
    else nextStep()
  } else {
    showToolbars.value = !showToolbars.value
  }
}

function onKeyDown(e: KeyboardEvent) {
  switch (e.key) {
    case 'ArrowRight':
      e.preventDefault()
      if (settings.value.direction === 'rtl') prevStep()
      else nextStep()
      break
    case 'ArrowLeft':
      e.preventDefault()
      if (settings.value.direction === 'rtl') nextStep()
      else prevStep()
      break
    case ' ':
    case 'PageDown':
    case 'ArrowDown':
      if (settings.value.mode !== 'webtoon') {
        e.preventDefault()
        nextStep()
      }
      break
    case 'PageUp':
    case 'ArrowUp':
      if (settings.value.mode !== 'webtoon') {
        e.preventDefault()
        prevStep()
      }
      break
    case 'Home':
      e.preventDefault()
      goToPage(1)
      break
    case 'End':
      e.preventDefault()
      goToPage(pages.value.length)
      break
    case 'm':
    case 'M':
      showToolbars.value = !showToolbars.value
      break
    case 'f':
    case 'F':
      void toggleFullscreen()
      break
    case 'Escape':
      if (showExplorer.value) showExplorer.value = false
      else if (showSettings.value) showSettings.value = false
      else if (showToolbars.value) showToolbars.value = false
      else closeReader()
      break
  }
}

async function toggleFullscreen() {
  if (!document.fullscreenElement) {
    await document.documentElement.requestFullscreen?.()
  } else {
    await document.exitFullscreen?.()
  }
}

function onFullscreenChange() {
  isFullscreen.value = Boolean(document.fullscreenElement)
}

function openSiblingBook(id: string) {
  void router.push(bookReaderRoute(id, incognito.value, readListId.value))
}

function closeReader() {
  if (document.fullscreenElement) {
    void document.exitFullscreen?.()
  }
  if (window.history.length > 1) {
    router.back()
  } else if (book.value) {
    void router.push({ name: '/book/[id]', params: { id: book.value.id } })
  } else {
    void router.push('/')
  }
}

// Preload upcoming pages
watch(
  [bookId, currentPage, pages],
  ([id, page, list]) => {
    if (!id || list.length === 0) return
    for (let offset = 1; offset <= 2; offset++) {
      const p = page + offset
      if (p <= list.length) {
        const url = bookPageUrl(id, p)
        if (url) {
          const img = new Image()
          img.src = url
        }
      }
    }
  },
  { immediate: true },
)

// Track page visibility in webtoon scroll mode
let observer: IntersectionObserver | null = null
watch(
  [() => settings.value.mode, webtoonScrollerRef, pages],
  async ([mode, container]) => {
    observer?.disconnect()
    observer = null
    if (mode !== 'webtoon' || !container || pages.value.length === 0) return

    await nextTick()
    const initialEl = container.querySelector(`[data-page-number="${currentPage.value}"]`)
    initialEl?.scrollIntoView({ behavior: 'auto' })

    observer = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          if (entry.isIntersecting) {
            const num = Number((entry.target as HTMLElement).dataset.pageNumber)
            if (!Number.isNaN(num) && num !== currentPage.value) {
              currentPage.value = num
              void saveProgressDebounced(bookId.value, num, pages.value.length)
            }
          }
        }
      },
      { root: container, threshold: 0.4 },
    )

    container.querySelectorAll('[data-page-number]').forEach((el) => observer?.observe(el))
  },
)

let loadSeq = 0

async function loadBook(id: string) {
  const seq = ++loadSeq
  isLoading.value = true
  loadError.value = false
  prevBook.value = null
  nextBook.value = null

  try {
    const [b, p] = await Promise.all([
      komgaGetBookById({ path: { bookId: id } }),
      komgaGetBookPages({ path: { bookId: id } }),
    ])

    if (seq !== loadSeq) return

    book.value = b ?? null
    pages.value = p ?? []

    if (!b || pages.value.length === 0) {
      loadError.value = true
      return
    }

    // Resume from last unread page (or page 1 if completed)
    const savedPage = b.readProgress && !b.readProgress.completed ? b.readProgress.page : 1
    currentPage.value = Math.max(1, Math.min(pages.value.length, savedPage))

    // Fetch series reading direction hint if series exists
    void komgaGetSeriesById({ path: { seriesId: b.seriesId } })
      .then((s) => {
        if (seq !== loadSeq) return
        if (s?.metadata.readingDirection === 'RIGHT_TO_LEFT') {
          settings.value.direction = 'rtl'
        } else if (s?.metadata.readingDirection === 'WEBTOON') {
          settings.value.mode = 'webtoon'
        }
      })
      .catch(() => {})

    // Fetch previous / next book in ReadList or Series
    if (readListId.value) {
      void komgaGetBookSiblingPreviousInReadList({
        path: { id: readListId.value, bookId: id },
      })
        .then((res) => {
          if (seq === loadSeq) prevBook.value = res ?? null
        })
        .catch(() => {})
      void komgaGetBookSiblingNextInReadList({
        path: { id: readListId.value, bookId: id },
      })
        .then((res) => {
          if (seq === loadSeq) nextBook.value = res ?? null
        })
        .catch(() => {})
    } else {
      void komgaGetBookSiblingPrevious({ path: { bookId: id } })
        .then((res) => {
          if (seq === loadSeq) prevBook.value = res ?? null
        })
        .catch(() => {})
      void komgaGetBookSiblingNext({ path: { bookId: id } })
        .then((res) => {
          if (seq === loadSeq) nextBook.value = res ?? null
        })
        .catch(() => {})
    }
  } catch {
    if (seq === loadSeq) loadError.value = true
  } finally {
    if (seq === loadSeq) {
      isLoading.value = false
      await nextTick()
      readerRootRef.value?.focus()
    }
  }
}

watch(
  bookId,
  (id) => {
    if (id) void loadBook(id)
  },
  { immediate: true },
)

onMounted(() => {
  document.addEventListener('fullscreenchange', onFullscreenChange)
})

onUnmounted(() => {
  observer?.disconnect()
  document.removeEventListener('fullscreenchange', onFullscreenChange)
  if (bookId.value) clearBook(bookId.value)
})
</script>

<style scoped>
.komga-reader {
  position: fixed;
  inset: 0;
  width: 100vw;
  height: 100vh;
  overflow: hidden;
  outline: none;
  user-select: none;
}

.komga-reader-center {
  width: 100%;
  height: 100%;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
}

.komga-reader-toolbar {
  position: fixed;
  left: 0;
  right: 0;
  z-index: 20;
  background-color: rgba(24, 24, 28, 0.9) !important;
  color: #fff !important;
  backdrop-filter: blur(8px);
}

.komga-reader-toolbar--top {
  top: 0;
}

.komga-reader-toolbar--bottom {
  bottom: 0;
}

.komga-reader-stage {
  width: 100%;
  height: 100%;
  overflow: auto;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.komga-reader-spread {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 4px;
  max-width: 100%;
  max-height: 100%;
}

.komga-reader-spread--rtl {
  flex-direction: row-reverse;
}

.komga-reader-img {
  display: block;
  object-fit: contain;
}

.komga-reader-img--screen {
  max-width: 100%;
  max-height: 100vh;
  width: auto;
  height: auto;
}

.komga-reader-img--width {
  width: 100%;
  height: auto;
}

.komga-reader-img--height {
  height: 100vh;
  width: auto;
}

.komga-reader-img--original {
  width: auto;
  height: auto;
}

.komga-reader-webtoon {
  width: 100%;
  height: 100%;
  overflow-y: auto;
  overflow-x: hidden;
}

.komga-reader-webtoon-page {
  display: flex;
  justify-content: center;
}

.komga-reader-webtoon-img {
  display: block;
  width: 100%;
  max-width: 960px;
  height: auto;
}

.komga-reader-webtoon-img--original {
  display: block;
  width: auto;
  max-width: 100%;
  height: auto;
}
</style>

<route lang="yaml">
meta:
  layout: single
  requiresRole: USER
</route>
