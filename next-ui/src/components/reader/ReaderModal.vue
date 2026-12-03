<template>
  <div
    v-if="readerStore.isOpen && readerStore.bookId"
    class="komga-reader-modal-backdrop"
    @pointerdown.self="onBackdropPointerDown"
  >
    <div
      ref="windowRef"
      class="komga-reader-window"
      :class="{
        'komga-reader-window--maximized': winBounds.maximized,
        'komga-reader-window--interacting': isInteracting,
      }"
      :style="windowStyle"
      role="dialog"
      aria-modal="true"
    >
        <!-- Invisible Top Hover Zone to reveal window drag bar without blocking reading -->
        <div
          class="komga-window-top-hover"
          @mouseenter="hoverTopBar = true"
        />

        <!-- Window Draggable Header Bar (hidden while reading unless hovered or toolbars toggled) -->
        <div
          v-if="showWindowBar"
          class="komga-reader-window-titlebar"
          @pointerdown="startMove"
          @dblclick="toggleMaximize"
          @mouseleave="hoverTopBar = false"
        >
          <div class="d-flex align-center ga-2 min-w-0 flex-1-1">
            <v-icon
              icon="i-mdi:drag"
              size="small"
              class="opacity-70 flex-shrink-0"
            />
            <span class="text-body-medium font-weight-medium text-truncate">
              {{ windowTitle }}
            </span>
            <v-chip
              v-if="pageTotal > 0"
              size="x-small"
              color="primary"
              variant="tonal"
              class="flex-shrink-0"
            >
              {{ pageCurrent }} / {{ pageTotal }}
            </v-chip>
            <span
              v-if="isInteracting && !winBounds.maximized"
              class="text-caption opacity-80 flex-shrink-0 ms-1"
            >
              {{ Math.round(clampedBounds.width) }} × {{ Math.round(clampedBounds.height) }}
            </span>
          </div>

          <div
            class="d-flex align-center ga-1 flex-shrink-0"
            @pointerdown.stop
          >
            <v-btn
              prepend-icon="i-mdi:open-in-new"
              size="x-small"
              variant="tonal"
              title="弹出到浏览器外独立窗口"
              @click="openExternalPopup"
            >
              独立弹窗
            </v-btn>
            <v-btn
              prepend-icon="i-mdi:fit-to-screen-outline"
              size="x-small"
              variant="text"
              title="重置默认窗口大小"
              @click="resetWindowSize"
            >
              重置大小
            </v-btn>
            <v-btn
              :icon="winBounds.maximized ? 'i-mdi:window-restore' : 'i-mdi:window-maximize'"
              size="x-small"
              variant="text"
              :title="winBounds.maximized ? '还原窗口大小' : '最大化窗口'"
              @click="toggleMaximize"
            />
            <v-btn
              :icon="isFullscreen ? 'i-mdi:fullscreen-exit' : 'i-mdi:fullscreen'"
              size="x-small"
              variant="text"
              title="全屏阅读"
              @click="toggleWindowFullscreen"
            />
            <v-btn
              icon="i-mdi:close"
              size="x-small"
              variant="text"
              title="关闭阅读弹窗 (Esc)"
              @click="closeModal"
            />
          </div>
        </div>

        <!-- Embedded Reader Body -->
        <div
          class="komga-reader-window-body"
          :class="{ 'komga-reader-window-body--with-chrome': showWindowBar }"
        >
          <ComicReader
            :book-id="readerStore.bookId"
            :incognito="readerStore.incognito"
            :read-list-id="readerStore.readListId"
            :initial-page="readerStore.initialPage"
            embedded
            @close="closeModal"
            @change-book="onChangeBook"
            @book-loaded="onBookLoaded"
            @page-change="onPageChange"
            @toolbars-change="onToolbarsChange"
          />
        </div>

        <!-- 8-Way Resize Handles (hidden when maximized) -->
        <template v-if="!winBounds.maximized">
          <div
            class="komga-resize komga-resize--n"
            @pointerdown="(e) => startResize('n', e)"
          />
          <div
            class="komga-resize komga-resize--s"
            @pointerdown="(e) => startResize('s', e)"
          />
          <div
            class="komga-resize komga-resize--e"
            @pointerdown="(e) => startResize('e', e)"
          />
          <div
            class="komga-resize komga-resize--w"
            @pointerdown="(e) => startResize('w', e)"
          />
          <div
            class="komga-resize komga-resize--nw"
            @pointerdown="(e) => startResize('nw', e)"
          />
          <div
            class="komga-resize komga-resize--ne"
            @pointerdown="(e) => startResize('ne', e)"
          />
          <div
            class="komga-resize komga-resize--sw"
            @pointerdown="(e) => startResize('sw', e)"
          />
          <div
            class="komga-resize komga-resize--se"
            title="拖拽调整阅读窗口大小"
            @pointerdown="(e) => startResize('se', e)"
          >
            <svg
              viewBox="0 0 12 12"
              width="12"
              height="12"
              class="komga-resize-grip-icon"
            >
              <path
                d="M11 3L3 11M11 7L7 11"
                stroke="currentColor"
                stroke-width="1.5"
                stroke-linecap="round"
              />
            </svg>
          </div>
        </template>
    </div>
  </div>
</template>

<script lang="ts" setup>
import { useStorage } from '@vueuse/core'
import ComicReader from '@/components/reader/ComicReader.vue'
import { openStandalonePopupWindow, useReaderStore } from '@/stores/reader'
import type { BookDto } from '@/generated/openapi'

interface WindowBoundsState {
  x: number | null
  y: number | null
  width: number
  height: number
  maximized: boolean
}

type ResizeDirection = 'n' | 's' | 'e' | 'w' | 'nw' | 'ne' | 'sw' | 'se'

const MIN_WIDTH = 360
const MIN_HEIGHT = 360
const VIEWPORT_MARGIN = 12

const readerStore = useReaderStore()

const windowRef = ref<HTMLElement | null>(null)
const loadedBook = ref<BookDto | null>(null)
const pageCurrent = ref(1)
const pageTotal = ref(0)
const isFullscreen = ref(false)
const isInteracting = ref(false)
const hoverTopBar = ref(false)
const readerToolbarsOpen = ref(false)

const showWindowBar = computed(
  () => readerToolbarsOpen.value || isInteracting.value || hoverTopBar.value,
)

const viewport = reactive({
  width: typeof window !== 'undefined' ? window.innerWidth : 1280,
  height: typeof window !== 'undefined' ? window.innerHeight : 800,
})

function updateViewport() {
  viewport.width = window.innerWidth
  viewport.height = window.innerHeight
}

function getDefaultBounds() {
  const vw = viewport.width
  const vh = viewport.height
  const w = Math.max(Math.min(MIN_WIDTH, vw - 16), Math.round(vw * 0.92))
  const h = Math.max(Math.min(MIN_HEIGHT, vh - 16), Math.round(vh * 0.9))
  return {
    width: w,
    height: h,
    x: Math.max(8, Math.round((vw - w) / 2)),
    y: Math.max(8, Math.round((vh - h) / 2)),
  }
}

const winBounds = useStorage<WindowBoundsState>('komga-next-reader-window-v2', {
  x: null,
  y: null,
  width: 0,
  height: 0,
  maximized: false,
})

const clampedBounds = computed(() => {
  const vw = viewport.width
  const vh = viewport.height
  const minW = Math.min(MIN_WIDTH, vw - 8)
  const minH = Math.min(MIN_HEIGHT, vh - 8)
  const def = getDefaultBounds()

  const width = Math.max(minW, Math.min(vw, winBounds.value.width || def.width))
  const height = Math.max(minH, Math.min(vh, winBounds.value.height || def.height))

  const rawX = winBounds.value.x ?? Math.round((vw - width) / 2)
  const rawY = winBounds.value.y ?? Math.round((vh - height) / 2)

  const maxX = Math.max(0, vw - width)
  const maxY = Math.max(0, vh - height)

  return {
    x: Math.max(0, Math.min(maxX, rawX)),
    y: Math.max(0, Math.min(maxY, rawY)),
    width,
    height,
  }
})

const windowStyle = computed(() => {
  if (winBounds.value.maximized) {
    return {
      left: '0px',
      top: '0px',
      width: '100vw',
      height: '100vh',
    }
  }
  const b = clampedBounds.value
  return {
    left: `${b.x}px`,
    top: `${b.y}px`,
    width: `${b.width}px`,
    height: `${b.height}px`,
  }
})

const windowTitle = computed(() => {
  if (!loadedBook.value) return '漫画阅读器'
  return loadedBook.value.oneshot
    ? loadedBook.value.metadata.title
    : `${loadedBook.value.seriesTitle} — ${loadedBook.value.metadata.title}`
})

function resetWindowSize() {
  const def = getDefaultBounds()
  winBounds.value = {
    x: def.x,
    y: def.y,
    width: def.width,
    height: def.height,
    maximized: false,
  }
}

function onBookLoaded(b: BookDto) {
  loadedBook.value = b
}

function onPageChange(p: number, total: number) {
  pageCurrent.value = p
  pageTotal.value = total
}

function onToolbarsChange(visible: boolean) {
  readerToolbarsOpen.value = visible
}

function toggleMaximize() {
  winBounds.value.maximized = !winBounds.value.maximized
}

async function toggleWindowFullscreen() {
  if (!document.fullscreenElement) {
    await (windowRef.value?.requestFullscreen?.() ?? document.documentElement.requestFullscreen?.())
  } else {
    await document.exitFullscreen?.()
  }
}

function onFullscreenChange() {
  isFullscreen.value = Boolean(document.fullscreenElement)
}

function openExternalPopup() {
  const popup = openStandalonePopupWindow(readerStore.bookId, {
    incognito: readerStore.incognito,
    readListId: readerStore.readListId,
    initialPage: pageCurrent.value > 1 ? pageCurrent.value : undefined,
  })
  if (popup) {
    closeModal()
  }
}

function closeModal() {
  if (document.fullscreenElement) {
    void document.exitFullscreen?.()
  }
  readerStore.close()
}

function onBackdropPointerDown() {
  // Ignore accidental close while finishing drag/resize
  if (isInteracting.value) return
  closeModal()
}

function onChangeBook(newBookId: string) {
  readerStore.openBook(newBookId, {
    incognito: readerStore.incognito,
    readListId: readerStore.readListId,
  })
}

// Dragging window position
function startMove(e: PointerEvent) {
  if (winBounds.value.maximized || e.button !== 0) return
  const target = e.currentTarget as HTMLElement
  target.setPointerCapture(e.pointerId)
  isInteracting.value = true

  const startX = e.clientX
  const startY = e.clientY
  const initial = { ...clampedBounds.value }

  function onMove(ev: PointerEvent) {
    const dx = ev.clientX - startX
    const dy = ev.clientY - startY
    const vw = viewport.width
    const vh = viewport.height
    const nextX = Math.max(0, Math.min(vw - initial.width, initial.x + dx))
    const nextY = Math.max(0, Math.min(vh - initial.height, initial.y + dy))
    winBounds.value.x = nextX
    winBounds.value.y = nextY
  }

  function onUp() {
    isInteracting.value = false
    target.removeEventListener('pointermove', onMove)
    target.removeEventListener('pointerup', onUp)
    target.removeEventListener('pointercancel', onUp)
  }

  target.addEventListener('pointermove', onMove)
  target.addEventListener('pointerup', onUp)
  target.addEventListener('pointercancel', onUp)
}

// 8-way Resizing
function startResize(dir: ResizeDirection, e: PointerEvent) {
  if (winBounds.value.maximized || e.button !== 0) return
  e.preventDefault()
  e.stopPropagation()

  const target = e.currentTarget as HTMLElement
  target.setPointerCapture(e.pointerId)
  isInteracting.value = true

  const startX = e.clientX
  const startY = e.clientY
  const initial = { ...clampedBounds.value }

  function onMove(ev: PointerEvent) {
    const dx = ev.clientX - startX
    const dy = ev.clientY - startY
    const vw = viewport.width
    const vh = viewport.height
    const minW = Math.min(MIN_WIDTH, vw - VIEWPORT_MARGIN)
    const minH = Math.min(MIN_HEIGHT, vh - VIEWPORT_MARGIN)

    let { x, y, width, height } = initial

    if (dir.includes('e')) {
      width = Math.max(minW, Math.min(vw - x, initial.width + dx))
    }
    if (dir.includes('s')) {
      height = Math.max(minH, Math.min(vh - y, initial.height + dy))
    }
    if (dir.includes('w')) {
      const right = initial.x + initial.width
      const newX = Math.max(0, Math.min(right - minW, initial.x + dx))
      width = right - newX
      x = newX
    }
    if (dir.includes('n')) {
      const bottom = initial.y + initial.height
      const newY = Math.max(0, Math.min(bottom - minH, initial.y + dy))
      height = bottom - newY
      y = newY
    }

    winBounds.value.x = Math.round(x)
    winBounds.value.y = Math.round(y)
    winBounds.value.width = Math.round(width)
    winBounds.value.height = Math.round(height)
  }

  function onUp() {
    isInteracting.value = false
    target.removeEventListener('pointermove', onMove)
    target.removeEventListener('pointerup', onUp)
    target.removeEventListener('pointercancel', onUp)
  }

  target.addEventListener('pointermove', onMove)
  target.addEventListener('pointerup', onUp)
  target.addEventListener('pointercancel', onUp)
}

watch(
  () => readerStore.isOpen,
  (open) => {
    if (open) {
      updateViewport()
      // Ensure stored dimensions are initialized reasonably on first run
      if (winBounds.value.x === null || winBounds.value.y === null) {
        const def = getDefaultBounds()
        winBounds.value.x = def.x
        winBounds.value.y = def.y
        winBounds.value.width = def.width
        winBounds.value.height = def.height
      }
    }
  },
)

onMounted(() => {
  window.addEventListener('resize', updateViewport)
  document.addEventListener('fullscreenchange', onFullscreenChange)
})

onUnmounted(() => {
  window.removeEventListener('resize', updateViewport)
  document.removeEventListener('fullscreenchange', onFullscreenChange)
})
</script>

<style scoped>
.komga-reader-modal-backdrop {
  position: fixed;
  inset: 0;
  z-index: 2400;
  background: rgba(0, 0, 0, 0.58);
  backdrop-filter: blur(3px);
}

.komga-reader-window {
  position: fixed;
  display: flex;
  flex-direction: column;
  border-radius: 10px;
  overflow: hidden;
  background: #0d0d10;
  border: 1px solid rgba(255, 255, 255, 0.28);
  box-shadow: 0 24px 72px rgba(0, 0, 0, 0.78);
  transition:
    width 0.12s ease,
    height 0.12s ease,
    left 0.12s ease,
    top 0.12s ease;
}

.komga-reader-window--interacting {
  transition: none !important;
  user-select: none;
}

.komga-reader-window--maximized {
  border-radius: 0;
  border: none;
}

.komga-window-top-hover {
  position: absolute;
  top: 0;
  left: 16px;
  right: 16px;
  height: 12px;
  z-index: 35;
}

.komga-reader-window-titlebar {
  position: absolute;
  top: 0;
  left: 0;
  right: 0;
  z-index: 36;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  height: 36px;
  padding: 0 10px;
  background: rgba(24, 24, 32, 0.92);
  color: #f3f4f6;
  border-bottom: 1px solid rgba(255, 255, 255, 0.14);
  backdrop-filter: blur(8px);
  cursor: move;
  user-select: none;
  touch-action: none;
}

.komga-reader-window-body {
  position: relative;
  display: flex;
  flex-direction: column;
  flex: 1;
  min-height: 0;
  height: 100%;
  overflow: hidden;
}

.komga-reader-window-body--with-chrome {
  padding-top: 36px;
}

.komga-resize {
  position: absolute;
  z-index: 40;
  touch-action: none;
}

.komga-resize--n {
  top: 0;
  left: 14px;
  right: 14px;
  height: 8px;
  cursor: ns-resize;
}

.komga-resize--s {
  bottom: 0;
  left: 14px;
  right: 14px;
  height: 8px;
  cursor: ns-resize;
}

.komga-resize--e {
  top: 14px;
  bottom: 14px;
  right: 0;
  width: 8px;
  cursor: ew-resize;
}

.komga-resize--w {
  top: 14px;
  bottom: 14px;
  left: 0;
  width: 8px;
  cursor: ew-resize;
}

.komga-resize--nw {
  top: 0;
  left: 0;
  width: 16px;
  height: 16px;
  cursor: nwse-resize;
}

.komga-resize--ne {
  top: 0;
  right: 0;
  width: 16px;
  height: 16px;
  cursor: nesw-resize;
}

.komga-resize--sw {
  bottom: 0;
  left: 0;
  width: 16px;
  height: 16px;
  cursor: nesw-resize;
}

.komga-resize--se {
  bottom: 0;
  right: 0;
  width: 22px;
  height: 22px;
  cursor: nwse-resize;
  display: flex;
  align-items: flex-end;
  justify-content: flex-end;
  padding: 3px;
  color: rgba(255, 255, 255, 0.72);
  background: linear-gradient(135deg, transparent 50%, rgba(255, 255, 255, 0.14) 50%);
}

.komga-resize--se:hover {
  color: #fff;
}

.komga-resize-grip-icon {
  pointer-events: none;
}
</style>
