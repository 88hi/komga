<template>
  <div
    ref="readerRootRef"
    class="komga-reader"
    :class="{ 'komga-reader--embedded': embedded }"
    :style="{ backgroundColor: settings.background }"
    tabindex="0"
  >
    <!-- Top Reader Control Bar -->
    <v-slide-y-transition>
      <div
        v-if="showToolbars"
        class="komga-reader-toolbar komga-reader-toolbar--top"
        @click.stop
      >
        <div class="komga-reader-toolbar-row">
          <div class="d-flex align-center ga-1 min-w-0 flex-1-1">
            <v-btn
              v-if="!embedded"
              icon="i-mdi:arrow-left"
              size="small"
              variant="text"
              title="返回"
              @click="handleClose"
            />

            <div class="text-body-medium font-weight-medium text-truncate px-1">
              <span v-if="book">
                <template v-if="!book.oneshot">{{ book.seriesTitle }} — </template>
                {{ book.metadata.title }}
              </span>
            </div>

            <v-chip
              v-if="pages.length > 0"
              size="x-small"
              variant="tonal"
              class="flex-shrink-0 ms-1"
            >
              {{ currentPage }} / {{ pages.length }}
            </v-chip>

            <v-icon
              v-if="incognito"
              icon="i-mdi:incognito"
              size="small"
              title="无痕阅读"
              class="ms-1 flex-shrink-0"
            />
          </div>

          <!-- Quick Mode Switcher -->
          <div class="d-flex align-center ga-1 flex-shrink-0 flex-wrap">
            <v-btn-toggle
              :model-value="quickModeValue"
              density="compact"
              variant="outlined"
              divided
              color="primary"
              class="komga-quick-toggle"
              @update:model-value="applyQuickMode"
            >
              <v-btn
                value="webtoon"
                size="x-small"
              >
                条漫
              </v-btn>
              <v-btn
                value="ltr"
                size="x-small"
              >
                左→右
              </v-btn>
              <v-btn
                value="rtl"
                size="x-small"
              >
                右→左
              </v-btn>
              <v-btn
                value="double"
                size="x-small"
              >
                双页
              </v-btn>
            </v-btn-toggle>

            <v-btn
              v-if="settings.zoom !== 100"
              size="x-small"
              variant="tonal"
              @click="settings.zoom = 100"
            >
              {{ settings.zoom }}%
            </v-btn>

            <v-btn
              v-if="!embedded && !isPopup"
              prepend-icon="i-mdi:picture-in-picture-bottom-right-outline"
              size="x-small"
              variant="tonal"
              title="切换为页内可调整大小浮窗"
              @click="emit('switchToModal', currentPage)"
            >
              浮窗
            </v-btn>

            <v-btn
              v-if="!embedded"
              :icon="isFullscreen ? 'i-mdi:fullscreen-exit' : 'i-mdi:fullscreen'"
              size="small"
              variant="text"
              title="全屏 (F)"
              @click="toggleFullscreen"
            />

            <v-btn
              icon="i-mdi:view-grid"
              size="small"
              variant="text"
              title="页面缩略图"
              @click="
                () => {
                  showExplorer = !showExplorer
                  if (showExplorer) showSettings = false
                }
              "
            />

            <v-btn
              icon="i-mdi:cog"
              size="small"
              variant="text"
              :color="showSettings ? 'primary' : undefined"
              title="阅读设置"
              @click="
                () => {
                  showSettings = !showSettings
                  if (showSettings) showExplorer = false
                }
              "
            />

            <v-menu location="bottom end">
              <template #activator="{ props: menuProps }">
                <v-btn
                  v-bind="menuProps"
                  icon="i-mdi:dots-vertical"
                  size="small"
                  variant="text"
                  title="更多操作"
                />
              </template>
              <v-list density="compact">
                <v-list-item
                  prepend-icon="i-mdi:download"
                  title="下载当前页图片"
                  @click="downloadCurrentPage"
                />
                <v-list-item
                  v-if="isAdmin"
                  prepend-icon="i-mdi:image-check-outline"
                  title="将当前页设为本书海报"
                  @click="setCurrentPageAsPoster('book')"
                />
                <v-list-item
                  v-if="isAdmin && book && !book.oneshot"
                  prepend-icon="i-mdi:image-multiple-outline"
                  title="将当前页设为系列海报"
                  @click="setCurrentPageAsPoster('series')"
                />
                <v-list-item
                  prepend-icon="i-mdi:help-circle-outline"
                  title="快捷键说明 (?)"
                  @click="showHelp = true"
                />
              </v-list>
            </v-menu>
          </div>
        </div>
      </div>
    </v-slide-y-transition>

    <!-- Compact bottom-right HUD when toolbars are hidden (no top bar blocking reading) -->
    <div
      v-if="settings.showPageIndicator && !showToolbars && pages.length > 0 && !isLoading"
      class="komga-reader-page-pill"
      @click.stop
    >
      <button
        type="button"
        class="komga-hud-btn"
        title="打开页面缩略图"
        @click="
          () => {
            showExplorer = !showExplorer
            if (showExplorer) showSettings = false
          }
        "
      >
        {{ currentPage }} / {{ pages.length }}
      </button>
      <span class="komga-hud-sep" />
      <button
        type="button"
        class="komga-hud-btn"
        title="展开顶部模式切换与进度栏 (快捷键 M / 右键)"
        @click="showToolbars = true"
      >
        {{ quickModeLabel }}
      </button>
      <template v-if="!embedded">
        <span class="komga-hud-sep" />
        <button
          type="button"
          class="komga-hud-btn"
          title="全屏隐藏浏览器双顶栏 (快捷键 F)"
          @click="toggleFullscreen"
        >
          <v-icon
            :icon="isFullscreen ? 'i-mdi:fullscreen-exit' : 'i-mdi:fullscreen'"
            size="14"
          />
          {{ isFullscreen ? '退出全屏' : '隐藏顶栏' }}
        </button>
      </template>
      <span class="komga-hud-sep" />
      <button
        type="button"
        class="komga-hud-btn"
        title="阅读器全面设置"
        @click="
          () => {
            showSettings = !showSettings
            if (showSettings) showExplorer = false
          }
        "
      >
        <v-icon
          icon="i-mdi:cog"
          size="14"
        />
        设置
      </button>
    </div>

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
      class="komga-reader-center pa-6 text-center"
      :class="isLightBackground ? 'text-black' : 'text-white'"
    >
      <v-icon
        icon="i-mdi:alert-circle-outline"
        size="48"
        color="error"
        class="mb-3"
      />
      <div class="text-title-medium mb-4">无法加载该漫画页面</div>
      <v-btn
        color="primary"
        @click="handleClose"
      >
        关闭
      </v-btn>
    </div>

    <!-- Continuous Vertical / Webtoon Mode -->
    <div
      v-else-if="readerMode === 'webtoon'"
      ref="webtoonScrollerRef"
      class="komga-reader-webtoon"
      :style="webtoonContainerStyle"
      @click="onWebtoonClick"
      @contextmenu.prevent="showToolbars = !showToolbars"
      @scroll.passive="onWebtoonScroll"
      @wheel="onStageWheel"
    >
      <div
        v-if="prevBook"
        class="d-flex justify-center pt-5 pb-2"
      >
        <v-btn
          prepend-icon="i-mdi:chevron-left"
          variant="tonal"
          size="small"
          @click.stop="openSiblingBook(prevBook.id, 'last')"
        >
          上一话：{{ prevBook.metadata.title }}
        </v-btn>
      </div>

      <div
        v-for="p in pages"
        :key="`${bookId}-${p.number}`"
        :data-page-number="p.number"
        class="komga-reader-webtoon-page"
        :style="{ marginBottom: `${settings.webtoonGap}px` }"
      >
        <img
          :src="bookPageUrl(bookId, p.number)"
          :alt="`Page ${p.number}`"
          loading="lazy"
          :class="webtoonImageClass"
          :style="[imageFilterStyle, webtoonImgStyle]"
          draggable="false"
        />
      </div>

      <div class="d-flex justify-center flex-wrap ga-3 py-8">
        <v-btn
          v-if="prevBook"
          prepend-icon="i-mdi:chevron-left"
          variant="tonal"
          @click.stop="openSiblingBook(prevBook.id, 'last')"
        >
          上一话
        </v-btn>
        <v-btn
          v-if="nextBook"
          append-icon="i-mdi:chevron-right"
          color="primary"
          @click.stop="openSiblingBook(nextBook.id, 'first')"
        >
          下一话：{{ nextBook.metadata.title }}
        </v-btn>
      </div>
    </div>

    <!-- Paged Mode (Single / Double, LTR / RTL) -->
    <div
      v-else
      ref="pagedStageRef"
      class="komga-reader-stage"
      :class="{
        'komga-reader-stage--fit-screen': settings.fit === 'screen' && settings.zoom <= 100,
        'komga-reader-stage--fit-width':
          (settings.fit === 'width' || settings.fit === 'widthShrinkOnly') && settings.zoom <= 100,
      }"
      @click="onStageClick"
      @contextmenu.prevent="showToolbars = !showToolbars"
      @dblclick="onStageDblClick"
      @wheel="onStageWheel"
      @touchstart.passive="onTouchStart"
      @touchend.passive="onTouchEnd"
    >
      <Transition
        :name="transitionName"
        mode="out-in"
      >
        <div
          :key="spreadKey"
          class="komga-reader-spread"
          :class="{
            'komga-reader-spread--rtl': readerDirection === 'rtl',
            'komga-reader-spread--fit': settings.fit === 'screen' || settings.fit === 'height',
            'komga-reader-spread--double': displayedPageNumbers.length > 1,
          }"
          :style="spreadZoomStyle"
        >
          <img
            v-for="pNum in displayedPageNumbers"
            :key="`${bookId}-${pNum}`"
            :src="bookPageUrl(bookId, pNum)"
            :alt="`Page ${pNum}`"
            :class="pagedImageClass"
            :style="imageFilterStyle"
            draggable="false"
          />
        </div>
      </Transition>
    </div>

    <!-- Bottom Toolbar -->
    <v-slide-y-reverse-transition>
      <div
        v-if="showToolbars && pages.length > 0"
        class="komga-reader-toolbar komga-reader-toolbar--bottom px-2"
        @click.stop
      >
        <div class="komga-reader-toolbar-row">
          <v-btn
            icon="i-mdi:skip-previous"
            size="small"
            variant="text"
            :disabled="!prevBook"
            :title="prevBook ? `上一话: ${prevBook.metadata.title}` : '没有上一话'"
            @click="prevBook && openSiblingBook(prevBook.id, 'last')"
          />
          <v-btn
            icon="i-mdi:page-first"
            size="small"
            variant="text"
            :disabled="currentPage <= 1"
            title="第一页 (Home)"
            @click="goToPage(1)"
          />
          <v-btn
            icon="i-mdi:chevron-left"
            size="small"
            variant="text"
            title="左翻页"
            @click="readerDirection === 'rtl' && readerMode !== 'webtoon' ? nextStep() : prevStep()"
          />

          <span class="text-body-small mx-1 flex-shrink-0">{{ currentPage }}</span>

          <v-slider
            :model-value="currentPage"
            :min="1"
            :max="pages.length"
            :step="1"
            hide-details
            thumb-label
            density="compact"
            color="primary"
            class="mx-2 flex-grow-1"
            @update:model-value="(val: number) => goToPage(val)"
          />

          <span class="text-body-small mx-1 flex-shrink-0">{{ pages.length }}</span>

          <v-btn
            icon="i-mdi:chevron-right"
            size="small"
            variant="text"
            title="右翻页"
            @click="readerDirection === 'rtl' && readerMode !== 'webtoon' ? prevStep() : nextStep()"
          />
          <v-btn
            icon="i-mdi:page-last"
            size="small"
            variant="text"
            :disabled="currentPage >= pages.length"
            title="最后一页 (End)"
            @click="goToPage(pages.length)"
          />
          <v-btn
            icon="i-mdi:skip-next"
            size="small"
            variant="text"
            :disabled="!nextBook"
            :title="nextBook ? `下一话: ${nextBook.metadata.title}` : '没有下一话'"
            @click="nextBook && openSiblingBook(nextBook.id, 'first')"
          />
        </div>
      </div>
    </v-slide-y-reverse-transition>

    <!-- Page Explorer Side Panel -->
    <v-slide-x-reverse-transition>
      <div
        v-if="showExplorer"
        class="komga-reader-panel"
        @click.stop
      >
        <div class="komga-reader-panel-header">
          <span class="text-subtitle-1 font-weight-medium">页面缩略图 ({{ pages.length }})</span>
          <v-btn
            icon="i-mdi:close"
            size="small"
            variant="text"
            @click="showExplorer = false"
          />
        </div>
        <div class="komga-reader-panel-body pa-3">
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
        </div>
      </div>
    </v-slide-x-reverse-transition>

    <!-- Comprehensive Settings Side Panel -->
    <v-slide-x-reverse-transition>
      <div
        v-if="showSettings"
        class="komga-reader-panel komga-reader-panel--settings"
        @click.stop
      >
        <div class="komga-reader-panel-header">
          <span class="text-subtitle-1 font-weight-medium">阅读器全面设置</span>
          <div class="d-flex align-center ga-1">
            <v-btn
              size="x-small"
              variant="text"
              color="warning"
              @click="resetSettings"
            >
              恢复默认
            </v-btn>
            <v-btn
              icon="i-mdi:close"
              size="small"
              variant="text"
              @click="showSettings = false"
            />
          </div>
        </div>

        <div class="komga-reader-panel-body pa-3">
          <!-- Section 1: Mode & Direction -->
          <div class="text-overline text-primary mb-1">打开方式与顶栏隐藏</div>

          <v-select
            v-model="readerStore.defaultOpenMode"
            :items="openModeOptions"
            density="compact"
            hide-details
            variant="outlined"
            class="mb-2"
          />

          <v-switch
            v-if="!embedded"
            v-model="settings.autoFullscreen"
            color="primary"
            density="compact"
            hide-details
            label="点击或翻页时自动全屏（隐藏浏览器两个顶栏）"
          />

          <div class="text-caption text-medium-emphasis mb-3">
            注：按 F 或点「隐藏顶栏」可全屏隐藏浏览器双栏；选「无栏小窗 (PiP)」可在 localhost/HTTPS 下自动去掉白色地址栏。
          </div>

          <div class="text-overline text-primary mb-1">阅读模式与方向</div>

          <v-btn-toggle
            v-model="readerMode"
            mandatory
            color="primary"
            density="compact"
            class="w-100 mb-3"
          >
            <v-btn
              value="single"
              class="flex-1-1"
            >
              单页
            </v-btn>
            <v-btn
              value="double"
              class="flex-1-1"
            >
              双页
            </v-btn>
            <v-btn
              value="webtoon"
              class="flex-1-1"
            >
              条漫
            </v-btn>
          </v-btn-toggle>

          <v-btn-toggle
            v-if="readerMode !== 'webtoon'"
            v-model="readerDirection"
            mandatory
            color="primary"
            density="compact"
            class="w-100 mb-2"
          >
            <v-btn
              value="ltr"
              class="flex-1-1"
            >
              左到右 →
            </v-btn>
            <v-btn
              value="rtl"
              class="flex-1-1"
            >
              ← 右到左 (日漫)
            </v-btn>
          </v-btn-toggle>

          <v-switch
            v-if="readerMode === 'double'"
            v-model="settings.doublePageSpreadOffset"
            color="primary"
            density="compact"
            hide-details
            label="双页模式首页封面单页显示"
          />

          <div class="d-flex align-center justify-space-between ga-2 mt-2">
            <span class="text-caption text-medium-emphasis">
              {{ activeModeSourceLabel }}
            </span>
            <v-btn
              v-if="activeModeSource === 'seriesOverride'"
              size="x-small"
              variant="tonal"
              color="primary"
              @click="clearCurrentSeriesOverride"
            >
              恢复跟随库设置
            </v-btn>
          </div>

          <v-divider class="my-3" />

          <!-- Section 2: Sizing & Webtoon Layout -->
          <div class="text-overline text-primary mb-2">缩放与版面</div>

          <v-select
            v-model="settings.fit"
            label="图片适应方式"
            density="compact"
            hide-details
            variant="outlined"
            class="mb-3"
            :items="fitOptions"
          />

          <div class="d-flex align-center justify-space-between text-caption">
            <span>画面缩放比例</span>
            <span>{{ settings.zoom }}%</span>
          </div>
          <div class="d-flex align-center ga-2 mb-2">
            <v-slider
              v-model="settings.zoom"
              :min="50"
              :max="250"
              :step="5"
              density="compact"
              hide-details
              color="primary"
            />
            <v-btn
              size="x-small"
              variant="tonal"
              @click="settings.zoom = 100"
            >
              100%
            </v-btn>
          </div>

          <template v-if="readerMode === 'webtoon'">
            <div class="d-flex align-center justify-space-between text-caption">
              <span>条漫最大宽度（0 = 铺满窗口）</span>
              <span>{{ settings.webtoonMaxWidth === 0 ? '铺满' : `${settings.webtoonMaxWidth}px` }}</span>
            </div>
            <v-slider
              v-model="settings.webtoonMaxWidth"
              :min="0"
              :max="1600"
              :step="40"
              density="compact"
              hide-details
              color="primary"
              class="mb-2"
            />

            <div class="d-flex align-center justify-space-between text-caption">
              <span>条漫左右留白</span>
              <span>{{ settings.webtoonPaddingPct }}%</span>
            </div>
            <v-slider
              v-model="settings.webtoonPaddingPct"
              :min="0"
              :max="35"
              :step="5"
              density="compact"
              hide-details
              color="primary"
              class="mb-2"
            />

            <div class="d-flex align-center justify-space-between text-caption">
              <span>条漫页间距</span>
              <span>{{ settings.webtoonGap }}px</span>
            </div>
            <v-slider
              v-model="settings.webtoonGap"
              :min="0"
              :max="40"
              :step="2"
              density="compact"
              hide-details
              color="primary"
              class="mb-1"
            />
          </template>

          <v-divider class="my-3" />

          <!-- Section 3: Controls & Behavior -->
          <div class="text-overline text-primary mb-2">交互与翻页</div>

          <v-select
            v-if="readerMode !== 'webtoon'"
            v-model="settings.tapZoneMode"
            label="点击翻页区域模式"
            density="compact"
            hide-details
            variant="outlined"
            class="mb-3"
            :items="tapZoneOptions"
          />

          <v-select
            v-if="readerMode !== 'webtoon'"
            v-model="settings.pageTransition"
            label="翻页动画效果"
            density="compact"
            hide-details
            variant="outlined"
            class="mb-2"
            :items="transitionOptions"
          />

          <v-switch
            v-if="readerMode !== 'webtoon'"
            v-model="settings.wheelFlip"
            color="primary"
            density="compact"
            hide-details
            label="分页模式支持鼠标滚轮翻页"
          />

          <v-switch
            v-if="readerMode !== 'webtoon'"
            v-model="settings.swipeFlip"
            color="primary"
            density="compact"
            hide-details
            label="触屏左右滑动手势翻页"
          />

          <v-switch
            v-model="settings.autoNextChapter"
            color="primary"
            density="compact"
            hide-details
            label="章末继续翻页自动切换下一话"
          />

          <v-switch
            v-model="settings.autoHideToolbars"
            color="primary"
            density="compact"
            hide-details
            label="翻页或滚动时自动隐藏上下工具栏"
          />

          <v-switch
            v-model="settings.showPageIndicator"
            color="primary"
            density="compact"
            hide-details
            label="隐藏工具栏时在右下角显示页码角标"
          />

          <div class="d-flex align-center justify-space-between text-caption mt-2">
            <span>后台预加载后续书籍</span>
            <span>{{ settings.preloadBooks === 0 ? '关闭' : `${settings.preloadBooks} 本` }}</span>
          </div>
          <v-slider
            v-model="settings.preloadBooks"
            :min="0"
            :max="5"
            :step="1"
            density="compact"
            hide-details
            color="primary"
          />
          <div class="text-caption text-medium-emphasis">
            后台预缓存接下来多本漫画的页面，切换下一话更流畅
          </div>

          <v-divider class="my-3" />

          <!-- Section 4: Appearance & Filters -->
          <div class="text-overline text-primary mb-2">背景与护眼滤镜</div>

          <v-btn-toggle
            v-model="settings.background"
            mandatory
            color="primary"
            density="compact"
            class="w-100 mb-3"
          >
            <v-btn
              value="#000000"
              size="x-small"
              class="flex-1-1"
            >
              纯黑
            </v-btn>
            <v-btn
              value="#1e1e1e"
              size="x-small"
              class="flex-1-1"
            >
              深灰
            </v-btn>
            <v-btn
              value="#2b2b30"
              size="x-small"
              class="flex-1-1"
            >
              炭灰
            </v-btn>
            <v-btn
              value="#f4ecd8"
              size="x-small"
              class="flex-1-1"
            >
              米黄
            </v-btn>
            <v-btn
              value="#ffffff"
              size="x-small"
              class="flex-1-1"
            >
              纯白
            </v-btn>
          </v-btn-toggle>

          <div class="d-flex align-center justify-space-between text-caption">
            <span>画面亮度</span>
            <span>{{ settings.brightness }}%</span>
          </div>
          <v-slider
            v-model="settings.brightness"
            :min="50"
            :max="130"
            :step="5"
            density="compact"
            hide-details
            color="primary"
            class="mb-2"
          />

          <div class="d-flex align-center justify-space-between text-caption">
            <span>画面对比度</span>
            <span>{{ settings.contrast }}%</span>
          </div>
          <v-slider
            v-model="settings.contrast"
            :min="70"
            :max="140"
            :step="5"
            density="compact"
            hide-details
            color="primary"
            class="mb-2"
          />

          <div class="d-flex align-center justify-space-between text-caption">
            <span>暖色护眼滤镜</span>
            <span>{{ settings.sepia }}%</span>
          </div>
          <v-slider
            v-model="settings.sepia"
            :min="0"
            :max="45"
            :step="5"
            density="compact"
            hide-details
            color="primary"
            class="mb-2"
          />

          <v-switch
            v-model="settings.grayscale"
            color="primary"
            density="compact"
            hide-details
            label="黑白灰度模式"
          />
        </div>
      </div>
    </v-slide-x-reverse-transition>

    <!-- Keyboard Shortcuts Help Dialog -->
    <v-dialog
      v-model="showHelp"
      max-width="440"
    >
      <v-card title="阅读器快捷键">
        <v-card-text class="text-body-medium">
          <v-table density="compact">
            <tbody>
              <tr>
                <td><code>← / →</code></td>
                <td>切换上一本 / 下一本书籍（上一本从最后一页衔接）</td>
              </tr>
              <tr>
                <td>点击画面左右区域</td>
                <td>上一页 / 下一页（分页模式，支持 RTL）</td>
              </tr>
              <tr>
                <td><code>Space / PageDown / ↓</code></td>
                <td>下一页（分页模式）</td>
              </tr>
              <tr>
                <td><code>PageUp / ↑</code></td>
                <td>上一页（分页模式）</td>
              </tr>
              <tr>
                <td><code>Home / End</code></td>
                <td>跳至第一页 / 最后一页</td>
              </tr>
              <tr>
                <td><code>双击画面</code> 或 <code>Ctrl + 滚轮</code></td>
                <td>快速放大 / 还原画面</td>
              </tr>
              <tr>
                <td><code>M</code> 或点击画面中心</td>
                <td>显示 / 隐藏工具栏</td>
              </tr>
              <tr>
                <td><code>F</code></td>
                <td>全屏 / 退出全屏</td>
              </tr>
              <tr>
                <td><code>Esc</code></td>
                <td>关闭面板或退出阅读器</td>
              </tr>
            </tbody>
          </v-table>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn
            color="primary"
            @click="showHelp = false"
          >
            知道了
          </v-btn>
        </v-card-actions>
      </v-card>
    </v-dialog>
  </div>
</template>

<script lang="ts" setup>
import { useDebounceFn, useStorage } from '@vueuse/core'
import { useCurrentUser } from '@/colada/users'
import { bookPageThumbnailUrl, bookPageUrl } from '@/api/images'
import { bookReaderRoute } from '@/api/links'
import { clearBook } from '@/colada/cache'
import { useImageCacheStore } from '@/stores/image-cache'
import { useMessagesStore } from '@/stores/messages'
import { useReaderStore } from '@/stores/reader'
import {
  type BookDto,
  type LibraryDto,
  type PageDto,
  komgaAddUserUploadedBookThumbnail,
  komgaAddUserUploadedSeriesThumbnail,
  komgaGetBookById,
  komgaGetBookPages,
  komgaGetBookSiblingNext,
  komgaGetBookSiblingNextInReadList,
  komgaGetBookSiblingPrevious,
  komgaGetBookSiblingPreviousInReadList,
  komgaGetLibraryById,
  komgaGetSeriesById,
  komgaMarkBookReadProgress,
} from '@/generated/openapi'
import {
  resolveReadingMode,
  type ReaderDirection,
  type ReaderMode,
  type ReadingModePreference,
  type ReadingModeSource,
} from '@/functions/reading-mode'

export type { ReaderMode, ReaderDirection }
export type ReaderFit = 'screen' | 'width' | 'widthShrinkOnly' | 'height' | 'original'
export type TapZoneMode = 'direction' | 'ltrFixed' | 'rtlFixed' | 'advanceOnly'
export type PageTransitionMode = 'none' | 'fade' | 'slide'

interface ReaderSettings {
  mode: ReaderMode
  direction: ReaderDirection
  fit: ReaderFit
  doublePageSpreadOffset: boolean
  followLibraryMode: boolean
  zoom: number
  webtoonMaxWidth: number
  webtoonPaddingPct: number
  webtoonGap: number
  tapZoneMode: TapZoneMode
  pageTransition: PageTransitionMode
  wheelFlip: boolean
  swipeFlip: boolean
  autoNextChapter: boolean
  autoHideToolbars: boolean
  autoFullscreen: boolean
  showPageIndicator: boolean
  preloadPages: number
  preloadBooks: number
  background: string
  brightness: number
  contrast: number
  sepia: number
  grayscale: boolean
}

const DEFAULT_SETTINGS: ReaderSettings = {
  mode: 'single',
  direction: 'ltr',
  fit: 'screen',
  doublePageSpreadOffset: true,
  followLibraryMode: true,
  zoom: 100,
  webtoonMaxWidth: 960,
  webtoonPaddingPct: 0,
  webtoonGap: 4,
  tapZoneMode: 'direction',
  pageTransition: 'fade',
  wheelFlip: true,
  swipeFlip: true,
  autoNextChapter: true,
  autoHideToolbars: false,
  autoFullscreen: false,
  showPageIndicator: true,
  preloadPages: 6,
  preloadBooks: 1,
  background: '#000000',
  brightness: 100,
  contrast: 100,
  sepia: 0,
  grayscale: false,
}

const openModeOptions = [
  { value: 'popup', title: '独立弹窗（浏览器外窗口·记住尺寸）' },
  { value: 'pip', title: '无栏小窗 PiP（独立于浏览器·隐藏地址栏）' },
  { value: 'modal', title: '页内浮动窗口（无浏览器顶栏）' },
  { value: 'page', title: '当前整页打开' },
]

const props = withDefaults(
  defineProps<{
    bookId: string
    incognito?: boolean
    readListId?: string
    embedded?: boolean
    isPopup?: boolean
    initialPage?: number
  }>(),
  {
    incognito: false,
    readListId: undefined,
    embedded: false,
    isPopup: false,
    initialPage: undefined,
  },
)

const emit = defineEmits<{
  close: []
  changeBook: [bookId: string]
  switchToModal: [page: number]
  bookLoaded: [book: BookDto]
  pageChange: [page: number, total: number]
  toolbarsChange: [visible: boolean]
}>()

const router = useRouter()
const { isAdmin } = useCurrentUser()
const messagesStore = useMessagesStore()
const readerStore = useReaderStore()

const settings = useStorage<ReaderSettings>('komga-next-reader-settings-v2', { ...DEFAULT_SETTINGS }, undefined, {
  mergeDefaults: true,
})

const seriesReadingOverrides = useStorage<Record<string, ReadingModePreference>>(
  'komga-next-series-reading-modes-v1',
  {},
)

const activeMode = ref<ReaderMode>(settings.value.mode)
const activeDirection = ref<ReaderDirection>(settings.value.direction)
const activeModeSource = ref<ReadingModeSource>('global')
const currentLibraryReadingMode = ref<string | undefined>(undefined)
const currentSeriesReadingDirection = ref<string | undefined>(undefined)

function applyUserReadingMode(nextMode: ReaderMode, nextDirection: ReaderDirection) {
  activeMode.value = nextMode
  activeDirection.value = nextDirection

  const seriesId = book.value?.seriesId
  if (seriesId) {
    seriesReadingOverrides.value = {
      ...seriesReadingOverrides.value,
      [seriesId]: { mode: nextMode, direction: nextDirection },
    }
    activeModeSource.value = 'seriesOverride'
  }

  const libMode = currentLibraryReadingMode.value?.trim().toUpperCase()
  if (!libMode || libMode === 'FOLLOW_GLOBAL') {
    settings.value.mode = nextMode
    settings.value.direction = nextDirection
  }
}

const readerMode = computed<ReaderMode>({
  get: () => activeMode.value,
  set: (val) => applyUserReadingMode(val, activeDirection.value),
})

const readerDirection = computed<ReaderDirection>({
  get: () => activeDirection.value,
  set: (val) => applyUserReadingMode(activeMode.value, val),
})

const activeModeSourceLabel = computed(() => {
  switch (activeModeSource.value) {
    case 'seriesOverride':
      return '当前生效：本系列单独调整（最优先）'
    case 'library':
      return '当前生效：所属库默认阅读模式（优先）'
    case 'seriesMeta':
      return '当前生效：系列元数据方向'
    default:
      return '当前生效：全局默认设置'
  }
})

function clearCurrentSeriesOverride() {
  const seriesId = book.value?.seriesId
  if (!seriesId) return
  if (seriesId in seriesReadingOverrides.value) {
    const next = { ...seriesReadingOverrides.value }
    delete next[seriesId]
    seriesReadingOverrides.value = next
  }
  const resolved = resolveReadingMode({
    seriesOverride: undefined,
    libraryReadingMode: currentLibraryReadingMode.value,
    seriesReadingDirection: currentSeriesReadingDirection.value,
    globalFallback: { mode: settings.value.mode, direction: settings.value.direction },
  })
  activeMode.value = resolved.mode
  activeDirection.value = resolved.direction
  activeModeSource.value = resolved.source
}

const fitOptions = [
  { value: 'screen', title: '适应窗口（完整显示）' },
  { value: 'width', title: '适应宽度（拉满横宽）' },
  { value: 'widthShrinkOnly', title: '适应宽度（仅缩小大图）' },
  { value: 'height', title: '适应高度' },
  { value: 'original', title: '原始图片尺寸' },
]

const tapZoneOptions = [
  { value: 'direction', title: '随阅读方向（LTR 左退右进，RTL 右退左进）' },
  { value: 'ltrFixed', title: '固定：左侧上一页 · 右侧下一页' },
  { value: 'rtlFixed', title: '固定：左侧下一页 · 右侧上一页' },
  { value: 'advanceOnly', title: '点击左右边缘均翻向下一页' },
]

const transitionOptions = [
  { value: 'none', title: '无动画（即时切换）' },
  { value: 'fade', title: '柔和淡入淡出' },
  { value: 'slide', title: '左右滑动过渡' },
]

const readerRootRef = ref<HTMLElement | null>(null)
const pagedStageRef = ref<HTMLElement | null>(null)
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
const showHelp = ref(false)
const isFullscreen = ref(false)
const slideDirection = ref<'forward' | 'backward'>('forward')

watch(
  showToolbars,
  (visible) => {
    emit('toolbarsChange', visible)
  },
  { immediate: true },
)

const isLightBackground = computed(
  () => settings.value.background === '#ffffff' || settings.value.background === '#f4ecd8',
)

const quickModeValue = computed(() => {
  if (readerMode.value === 'webtoon') return 'webtoon'
  if (readerMode.value === 'double') return 'double'
  return readerDirection.value === 'rtl' ? 'rtl' : 'ltr'
})

const quickModeLabel = computed(() => {
  switch (quickModeValue.value) {
    case 'webtoon':
      return '条漫'
    case 'rtl':
      return '右→左'
    case 'double':
      return '双页'
    default:
      return '左→右'
  }
})

function applyQuickMode(val: string) {
  if (val === 'webtoon') {
    applyUserReadingMode('webtoon', activeDirection.value)
  } else if (val === 'ltr') {
    applyUserReadingMode('single', 'ltr')
  } else if (val === 'rtl') {
    applyUserReadingMode('single', 'rtl')
  } else if (val === 'double') {
    applyUserReadingMode('double', activeDirection.value)
  }
}

function resetSettings() {
  Object.assign(settings.value, { ...DEFAULT_SETTINGS })
  clearCurrentSeriesOverride()
}

function isLandscape(pageNum: number): boolean {
  const p = pages.value[pageNum - 1]
  if (!p?.width || !p?.height) return false
  return p.width > p.height
}

const displayedPageNumbers = computed<number[]>(() => {
  if (pages.value.length === 0) return []
  if (readerMode.value !== 'double') return [currentPage.value]

  const p1 = currentPage.value
  if (p1 === 1 && settings.value.doublePageSpreadOffset) return [1]
  if (isLandscape(p1)) return [p1]

  const p2 = p1 + 1
  if (p2 <= pages.value.length && !isLandscape(p2)) {
    return [p1, p2]
  }
  return [p1]
})

const spreadKey = computed(() => `${props.bookId}-${displayedPageNumbers.value.join('-')}`)

const transitionName = computed(() => {
  if (settings.value.pageTransition === 'none') return ''
  if (settings.value.pageTransition === 'fade') return 'komga-fade'
  return slideDirection.value === 'forward' ? 'komga-slide-next' : 'komga-slide-prev'
})

const pagedImageClass = computed(() => `komga-reader-img komga-reader-img--${settings.value.fit}`)
const webtoonImageClass = computed(() =>
  settings.value.fit === 'original' ? 'komga-reader-webtoon-img--original' : 'komga-reader-webtoon-img',
)

const imageFilterStyle = computed(() => {
  const filters: string[] = []
  if (settings.value.brightness !== 100) filters.push(`brightness(${settings.value.brightness}%)`)
  if (settings.value.contrast !== 100) filters.push(`contrast(${settings.value.contrast}%)`)
  if (settings.value.sepia > 0) filters.push(`sepia(${settings.value.sepia}%)`)
  if (settings.value.grayscale) filters.push('grayscale(100%)')
  return filters.length > 0 ? { filter: filters.join(' ') } : {}
})

const spreadZoomStyle = computed(() => {
  if (settings.value.zoom === 100) return {}
  return {
    transform: `scale(${settings.value.zoom / 100})`,
    transformOrigin: 'center center',
  }
})

const webtoonContainerStyle = computed(() => ({
  paddingLeft: `${settings.value.webtoonPaddingPct}%`,
  paddingRight: `${settings.value.webtoonPaddingPct}%`,
}))

const webtoonImgStyle = computed(() => {
  const style: Record<string, string> = {}
  if (settings.value.fit !== 'original') {
    if (settings.value.webtoonMaxWidth > 0) {
      const scaled = Math.round((settings.value.webtoonMaxWidth * settings.value.zoom) / 100)
      style.maxWidth = `${scaled}px`
    } else {
      style.maxWidth = 'none'
      style.width = `${settings.value.zoom}%`
    }
  } else if (settings.value.zoom !== 100) {
    style.transform = `scale(${settings.value.zoom / 100})`
    style.transformOrigin = 'top center'
  }
  return style
})

const saveProgressDebounced = useDebounceFn((id: string, page: number, total: number) => {
  if (props.incognito || total <= 0) return
  void komgaMarkBookReadProgress({
    path: { bookId: id },
    body: { page, completed: page >= total },
  }).catch(() => {})
}, 350)

function goToPage(pageNum: number) {
  if (pages.value.length === 0) return
  const clamped = Math.max(1, Math.min(pages.value.length, pageNum))
  slideDirection.value = clamped >= currentPage.value ? 'forward' : 'backward'

  let target = clamped
  if (readerMode.value === 'double' && settings.value.doublePageSpreadOffset && target > 1) {
    if (target % 2 === 1 && !isLandscape(target) && !isLandscape(target - 1)) {
      target = target - 1
    }
  }

  currentPage.value = target
  emit('pageChange', target, pages.value.length)
  void saveProgressDebounced(props.bookId, target, pages.value.length)

  if (readerMode.value === 'webtoon') {
    const el = webtoonScrollerRef.value?.querySelector(`[data-page-number="${target}"]`)
    el?.scrollIntoView({ behavior: 'auto' })
  } else if (pagedStageRef.value) {
    pagedStageRef.value.scrollTop = 0
  }
}

function maybeAutoHide() {
  if (settings.value.autoHideToolbars && !showSettings.value && !showExplorer.value) {
    showToolbars.value = false
  }
}

function nextStep() {
  if (pages.value.length === 0) return
  maybeAutoHide()
  const step = displayedPageNumbers.value.length
  const next = currentPage.value + step
  if (next <= pages.value.length) {
    goToPage(next)
  } else if (settings.value.autoNextChapter && nextBook.value) {
    openSiblingBook(nextBook.value.id, 'first')
  }
}

function prevStep() {
  if (pages.value.length === 0) return
  maybeAutoHide()
  if (currentPage.value <= 1) {
    if (settings.value.autoNextChapter && prevBook.value) {
      openSiblingBook(prevBook.value.id, 'last')
    }
    return
  }

  if (readerMode.value === 'double') {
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

function maybeTriggerAutoFullscreen() {
  if (!settings.value.autoFullscreen || props.embedded || document.fullscreenElement) return
  void document.documentElement.requestFullscreen?.().catch(() => {})
}

function onStageClick(e: MouseEvent) {
  maybeTriggerAutoFullscreen()
  if (showSettings.value || showExplorer.value) {
    showSettings.value = false
    showExplorer.value = false
    return
  }

  const rect = (e.currentTarget as HTMLElement).getBoundingClientRect()
  const ratio = (e.clientX - rect.left) / rect.width

  if (ratio >= 0.3 && ratio <= 0.7) {
    showToolbars.value = !showToolbars.value
    return
  }

  const isLeft = ratio < 0.3
  if (settings.value.tapZoneMode === 'advanceOnly') {
    nextStep()
  } else if (settings.value.tapZoneMode === 'ltrFixed') {
    if (isLeft) prevStep()
    else nextStep()
  } else if (settings.value.tapZoneMode === 'rtlFixed') {
    if (isLeft) nextStep()
    else prevStep()
  } else {
    if (readerDirection.value === 'rtl') {
      if (isLeft) nextStep()
      else prevStep()
    } else {
      if (isLeft) prevStep()
      else nextStep()
    }
  }
}

function onStageDblClick() {
  settings.value.zoom = settings.value.zoom === 100 ? 150 : 100
}

function onWebtoonClick(e: MouseEvent) {
  maybeTriggerAutoFullscreen()
  if (showSettings.value || showExplorer.value) {
    showSettings.value = false
    showExplorer.value = false
    return
  }
  const target = e.target as HTMLElement
  if (target.closest('button, a')) return
  showToolbars.value = !showToolbars.value
}

let lastWebtoonScrollTop = 0
let webtoonAutoSwitchReadyAt = 0
let webtoonAutoSwitching = false
const pendingStartPosition = ref<'first' | 'last' | null>(null)
const route = useRoute()

function tryWebtoonAutoNextBook(el: HTMLElement | null) {
  if (
    !el ||
    readerMode.value !== 'webtoon' ||
    !settings.value.autoNextChapter ||
    !nextBook.value ||
    isLoading.value ||
    webtoonAutoSwitching ||
    Date.now() < webtoonAutoSwitchReadyAt
  ) {
    return
  }

  const reachedBottom = el.scrollTop + el.clientHeight >= el.scrollHeight - 24
  const nearLastPage = currentPage.value >= Math.max(1, pages.value.length - 1)
  if (reachedBottom && (nearLastPage || el.scrollTop > 120)) {
    webtoonAutoSwitching = true
    openSiblingBook(nextBook.value.id, 'first')
  }
}

function onWebtoonScroll() {
  maybeAutoHide()
  const el = webtoonScrollerRef.value
  if (!el) return
  const scrollingDown = el.scrollTop > lastWebtoonScrollTop
  lastWebtoonScrollTop = el.scrollTop

  if (scrollingDown && el.scrollHeight > el.clientHeight + 20) {
    tryWebtoonAutoNextBook(el)
  }
}

let lastWheelTime = 0
function onStageWheel(e: WheelEvent) {
  if (e.ctrlKey || e.metaKey) {
    e.preventDefault()
    const delta = e.deltaY < 0 ? 10 : -10
    settings.value.zoom = Math.max(50, Math.min(250, settings.value.zoom + delta))
    return
  }

  if (readerMode.value === 'webtoon') {
    if (e.deltaY > 15) {
      tryWebtoonAutoNextBook(webtoonScrollerRef.value)
    }
    return
  }

  if (!settings.value.wheelFlip) return
  if (Math.abs(e.deltaY) < 15) return

  const stage = pagedStageRef.value
  if (stage && stage.scrollHeight > stage.clientHeight + 4) {
    const atTop = stage.scrollTop <= 2
    const atBottom = stage.scrollTop + stage.clientHeight >= stage.scrollHeight - 2
    if ((e.deltaY < 0 && !atTop) || (e.deltaY > 0 && !atBottom)) return
  }

  const now = Date.now()
  if (now - lastWheelTime < 140) return
  lastWheelTime = now

  e.preventDefault()
  if (e.deltaY > 0) nextStep()
  else prevStep()
}

let touchStartX = 0
let touchStartY = 0
function onTouchStart(e: TouchEvent) {
  if (e.touches.length !== 1) return
  touchStartX = e.touches[0]!.clientX
  touchStartY = e.touches[0]!.clientY
}

function onTouchEnd(e: TouchEvent) {
  if (!settings.value.swipeFlip || readerMode.value === 'webtoon' || e.changedTouches.length !== 1) return
  const dx = e.changedTouches[0]!.clientX - touchStartX
  const dy = e.changedTouches[0]!.clientY - touchStartY
  if (Math.abs(dx) < 48 || Math.abs(dx) < Math.abs(dy) * 1.2) return

  if (dx < 0) {
    if (readerDirection.value === 'rtl') prevStep()
    else nextStep()
  } else {
    if (readerDirection.value === 'rtl') nextStep()
    else prevStep()
  }
}

function onKeyDown(e: KeyboardEvent) {
  const target = e.target as HTMLElement | null
  if (
    target &&
    (target.tagName === 'INPUT' ||
      target.tagName === 'TEXTAREA' ||
      target.tagName === 'SELECT' ||
      target.isContentEditable)
  ) {
    return
  }

  switch (e.key) {
    case 'ArrowRight':
      e.preventDefault()
      if (nextBook.value) {
        openSiblingBook(nextBook.value.id, 'first')
      }
      break
    case 'ArrowLeft':
      e.preventDefault()
      if (prevBook.value) {
        openSiblingBook(prevBook.value.id, 'last')
      }
      break
    case ' ':
    case 'PageDown':
    case 'ArrowDown':
      if (readerMode.value !== 'webtoon') {
        e.preventDefault()
        nextStep()
      }
      break
    case 'PageUp':
    case 'ArrowUp':
      if (readerMode.value !== 'webtoon') {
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
    case '?':
      showHelp.value = !showHelp.value
      break
    case 'f':
    case 'F':
      if (!props.embedded) void toggleFullscreen()
      break
    case 'Escape':
      if (showHelp.value) showHelp.value = false
      else if (showExplorer.value) showExplorer.value = false
      else if (showSettings.value) showSettings.value = false
      else if (showToolbars.value) showToolbars.value = false
      else handleClose()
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

function openSiblingBook(id: string, position: 'first' | 'last' = 'first') {
  pendingStartPosition.value = position
  if (props.embedded) {
    emit('changeBook', id)
  } else {
    const target = bookReaderRoute(id, props.incognito, props.readListId)
    if (typeof target === 'object' && target !== null) {
      const extraQuery: Record<string, string> = {}
      if (props.isPopup) extraQuery.popup = '1'
      if (route.query.pip === '1') extraQuery.pip = '1'
      if (Object.keys(extraQuery).length > 0) {
        void router.push({
          ...target,
          query: { ...(target.query as Record<string, string>), ...extraQuery },
        })
        return
      }
    }
    void router.push(target)
  }
}

function handleClose() {
  if (!props.embedded && document.fullscreenElement) {
    void document.exitFullscreen?.()
  }
  emit('close')
}

function downloadCurrentPage() {
  const url = bookPageUrl(props.bookId, currentPage.value)
  if (!url) return
  const a = document.createElement('a')
  a.href = url
  a.download = `${book.value?.metadata.title || 'page'}_${currentPage.value}.jpg`
  a.click()
}

async function setCurrentPageAsPoster(target: 'book' | 'series') {
  if (!book.value) return
  try {
    const imgUrl = bookPageUrl(props.bookId, currentPage.value)
    if (!imgUrl) return
    const resp = await fetch(imgUrl, { credentials: 'include' })
    const blob = await resp.blob()
    const file = new File([blob], `poster_${currentPage.value}.jpg`, {
      type: blob.type || 'image/jpeg',
    })

    const cacheStore = useImageCacheStore()
    if (target === 'book') {
      await komgaAddUserUploadedBookThumbnail({
        path: { bookId: book.value.id },
        query: { selected: true },
        body: { file },
      })
      cacheStore.bustCache(book.value.id)
    } else {
      await komgaAddUserUploadedSeriesThumbnail({
        path: { seriesId: book.value.seriesId },
        query: { selected: true },
        body: { file },
      })
      cacheStore.bustCache(book.value.seriesId)
    }
    messagesStore.messages.push({
      message: target === 'book' ? '已将当前页设为本书海报' : '已将当前页设为系列海报',
    })
  } catch {
    messagesStore.messages.push({ message: '设置海报失败' })
  }
}

const preloadedImageUrls = new Set<string>()
const preloadedBookCache = new Map<string, { book: BookDto; pages: PageDto[] }>()

function preloadImageUrl(url: string | undefined): Promise<void> {
  if (!url || preloadedImageUrls.has(url)) return Promise.resolve()
  preloadedImageUrls.add(url)
  if (preloadedImageUrls.size > 400) {
    const first = preloadedImageUrls.values().next().value
    if (first) preloadedImageUrls.delete(first)
  }
  return new Promise((resolve) => {
    const img = new Image()
    img.onload = () => resolve()
    img.onerror = () => resolve()
    img.src = url
  })
}

function cachePreloadedBook(b: BookDto, p: PageDto[]) {
  preloadedBookCache.set(b.id, { book: b, pages: p })
  if (preloadedBookCache.size > 12) {
    const firstKey = preloadedBookCache.keys().next().value
    if (firstKey) preloadedBookCache.delete(firstKey)
  }
}

// Preload upcoming pages in the current book automatically
watch(
  [() => props.bookId, currentPage, pages],
  ([id, page, list]) => {
    if (!id || list.length === 0) return
    const count = 6
    for (let offset = 1; offset <= count; offset++) {
      const p = page + offset
      if (p <= list.length) {
        void preloadImageUrl(bookPageUrl(id, p))
      }
    }
  },
  { immediate: true },
)

// Preload upcoming books (metadata + page list + images) in the background
let preloadBooksSeq = 0
watch(
  [() => props.bookId, () => props.readListId, () => settings.value.preloadBooks],
  async ([startBookId, readListId, rawCount]) => {
    const seq = ++preloadBooksSeq
    const bookCount = Math.max(0, Math.min(5, Math.round(rawCount ?? 0)))
    if (!startBookId || bookCount <= 0) return

    let cursorId = startBookId
    for (let step = 1; step <= bookCount; step++) {
      if (seq !== preloadBooksSeq) return
      let sibling: BookDto | undefined
      try {
        sibling = readListId
          ? await komgaGetBookSiblingNextInReadList({
              path: { id: readListId, bookId: cursorId },
            })
          : await komgaGetBookSiblingNext({ path: { bookId: cursorId } })
      } catch {
        break
      }

      if (!sibling || seq !== preloadBooksSeq) break
      cursorId = sibling.id

      let siblingPages = preloadedBookCache.get(sibling.id)?.pages
      if (!siblingPages) {
        try {
          siblingPages = (await komgaGetBookPages({ path: { bookId: sibling.id } })) ?? []
          if (siblingPages.length > 0) {
            cachePreloadedBook(sibling, siblingPages)
          }
        } catch {
          continue
        }
      }

      if (seq !== preloadBooksSeq || !siblingPages || siblingPages.length === 0) continue

      // Preload up to 30 pages for the immediate next book, 8 pages for further books, in small batches
      const maxPagesToPreload = step === 1 ? Math.min(30, siblingPages.length) : Math.min(8, siblingPages.length)
      const batchSize = 3
      for (let i = 0; i < maxPagesToPreload; i += batchSize) {
        if (seq !== preloadBooksSeq) return
        const batch = siblingPages.slice(i, i + batchSize)
        await Promise.all(batch.map((pg) => preloadImageUrl(bookPageUrl(sibling.id, pg.number))))
      }
    }
  },
  { immediate: true },
)

// Track page visibility in webtoon scroll mode
let observer: IntersectionObserver | null = null
watch(
  [readerMode, webtoonScrollerRef, pages],
  async ([mode, container]) => {
    observer?.disconnect()
    observer = null
    if (mode !== 'webtoon' || !container || pages.value.length === 0) return

    await nextTick()
    const initialEl = container.querySelector(`[data-page-number="${currentPage.value}"]`)
    initialEl?.scrollIntoView({
      behavior: 'auto',
      block: currentPage.value >= pages.value.length ? 'end' : 'start',
    })

    observer = new IntersectionObserver(
      (entries) => {
        for (const entry of entries) {
          if (entry.isIntersecting) {
            const num = Number((entry.target as HTMLElement).dataset.pageNumber)
            if (!Number.isNaN(num) && num !== currentPage.value) {
              currentPage.value = num
              emit('pageChange', num, pages.value.length)
              void saveProgressDebounced(props.bookId, num, pages.value.length)
            }
          }
        }
      },
      { root: container, threshold: 0.05 },
    )

    container.querySelectorAll('[data-page-number]').forEach((el) => observer?.observe(el))
  },
)

function applyResolvedReadingMode(
  seriesId: string,
  library: LibraryDto | undefined,
  readingDirection?: string,
) {
  const libMode =
    library && 'readingMode' in library && typeof library.readingMode === 'string'
      ? library.readingMode
      : undefined
  currentLibraryReadingMode.value = libMode
  currentSeriesReadingDirection.value = readingDirection

  const resolved = resolveReadingMode({
    seriesOverride: seriesReadingOverrides.value[seriesId],
    libraryReadingMode: libMode,
    seriesReadingDirection: readingDirection,
    globalFallback: {
      mode: settings.value.mode,
      direction: settings.value.direction,
    },
  })

  activeMode.value = resolved.mode
  activeDirection.value = resolved.direction
  activeModeSource.value = resolved.source
}

let loadSeq = 0

async function loadBook(id: string) {
  const seq = ++loadSeq
  isLoading.value = true
  loadError.value = false
  prevBook.value = null
  nextBook.value = null

  try {
    const cached = preloadedBookCache.get(id)
    const [b, p] = cached
      ? [cached.book, cached.pages]
      : await Promise.all([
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
    if (!cached) {
      cachePreloadedBook(b, pages.value)
    }

    emit('bookLoaded', b)

    // Always resolve reading mode first so double-page last-page alignment uses the right mode
    const [libRes, seriesRes] = await Promise.all([
      komgaGetLibraryById({ path: { libraryId: b.libraryId } }).catch(() => undefined),
      komgaGetSeriesById({ path: { seriesId: b.seriesId } }).catch(() => undefined),
    ])
    if (seq !== loadSeq) return
    applyResolvedReadingMode(b.seriesId, libRes, seriesRes?.metadata.readingDirection)

    const startPos = pendingStartPosition.value
    pendingStartPosition.value = null

    let savedPage: number
    if (startPos === 'last') {
      savedPage = pages.value.length
      if (readerMode.value === 'double' && settings.value.doublePageSpreadOffset && savedPage > 1) {
        if (savedPage % 2 === 1 && !isLandscape(savedPage) && !isLandscape(savedPage - 1)) {
          savedPage = savedPage - 1
        }
      }
    } else if (startPos === 'first') {
      savedPage = 1
    } else {
      savedPage =
        props.initialPage && props.initialPage > 0
          ? props.initialPage
          : b.readProgress && !b.readProgress.completed
            ? b.readProgress.page
            : 1
    }

    currentPage.value = Math.max(1, Math.min(pages.value.length, savedPage))
    emit('pageChange', currentPage.value, pages.value.length)

    if (props.readListId) {
      void komgaGetBookSiblingPreviousInReadList({
        path: { id: props.readListId, bookId: id },
      })
        .then((res) => {
          if (seq === loadSeq) prevBook.value = res ?? null
        })
        .catch(() => {})
      void komgaGetBookSiblingNextInReadList({
        path: { id: props.readListId, bookId: id },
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
      webtoonAutoSwitching = false
      webtoonAutoSwitchReadyAt = Date.now() + 900
      await nextTick()
      if (readerMode.value === 'webtoon' && webtoonScrollerRef.value) {
        const targetEl = webtoonScrollerRef.value.querySelector(
          `[data-page-number="${currentPage.value}"]`,
        )
        targetEl?.scrollIntoView({
          behavior: 'auto',
          block: currentPage.value >= pages.value.length ? 'end' : 'start',
        })
        lastWebtoonScrollTop = webtoonScrollerRef.value.scrollTop
      }
      readerRootRef.value?.focus({ preventScroll: true })
    }
  }
}

watch(
  () => props.bookId,
  (id, oldId) => {
    if (oldId) clearBook(oldId)
    if (id) void loadBook(id)
  },
  { immediate: true },
)

onMounted(() => {
  document.addEventListener('fullscreenchange', onFullscreenChange)
  window.addEventListener('keydown', onKeyDown)
})

onUnmounted(() => {
  observer?.disconnect()
  document.removeEventListener('fullscreenchange', onFullscreenChange)
  window.removeEventListener('keydown', onKeyDown)
  if (props.bookId) clearBook(props.bookId)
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

.komga-reader--embedded {
  position: relative;
  inset: auto;
  display: flex;
  flex-direction: column;
  flex: 1;
  min-height: 0;
  width: 100%;
  height: 100%;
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
  position: absolute;
  left: 0;
  right: 0;
  z-index: 20;
  background-color: rgba(20, 20, 26, 0.9);
  color: #fff;
  backdrop-filter: blur(8px);
}

.komga-reader-toolbar--top {
  top: 0;
  border-bottom: 1px solid rgba(255, 255, 255, 0.1);
}

.komga-reader-toolbar--bottom {
  bottom: 0;
  border-top: 1px solid rgba(255, 255, 255, 0.1);
}

.komga-reader-toolbar-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 6px;
  min-height: 44px;
  padding: 4px 8px;
}

.komga-quick-toggle {
  height: 28px !important;
}

.komga-reader-page-pill {
  position: absolute;
  right: 14px;
  bottom: 14px;
  z-index: 15;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 10px;
  border-radius: 999px;
  border: 1px solid rgba(255, 255, 255, 0.16);
  background: rgba(18, 18, 24, 0.76);
  color: #fff;
  font-size: 12px;
  backdrop-filter: blur(8px);
  box-shadow: 0 4px 14px rgba(0, 0, 0, 0.35);
}

.komga-hud-btn {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  background: transparent;
  border: none;
  color: inherit;
  font: inherit;
  padding: 2px 4px;
  border-radius: 6px;
  cursor: pointer;
}

.komga-hud-btn:hover {
  background: rgba(255, 255, 255, 0.14);
}

.komga-hud-sep {
  width: 1px;
  height: 12px;
  background: rgba(255, 255, 255, 0.22);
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

.komga-reader-stage--fit-screen {
  overflow: hidden;
}

.komga-reader-stage--fit-width {
  align-items: flex-start;
  overflow-x: hidden;
  overflow-y: auto;
}

.komga-reader-spread {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 4px;
  max-width: 100%;
  max-height: 100%;
  box-sizing: border-box;
  transition: transform 0.15s ease;
}

.komga-reader-spread--fit {
  width: 100%;
  height: 100%;
}

.komga-reader-spread--double {
  width: 100%;
  max-width: 100%;
}

.komga-reader-spread--rtl {
  flex-direction: row-reverse;
}

.komga-reader-img {
  display: block;
  object-fit: contain;
  min-width: 0;
  min-height: 0;
}

.komga-reader-img--screen {
  max-width: 100%;
  max-height: 100%;
  width: auto;
  height: auto;
}

.komga-reader-spread--double .komga-reader-img--screen {
  max-width: calc(50% - 2px);
  max-height: 100%;
  flex: 0 1 auto;
}

.komga-reader-img--width {
  width: 100%;
  max-width: 100%;
  height: auto;
}

.komga-reader-spread--double .komga-reader-img--width {
  width: calc(50% - 2px);
  max-width: calc(50% - 2px);
  flex: 0 1 calc(50% - 2px);
}

.komga-reader-img--widthShrinkOnly {
  max-width: 100%;
  width: auto;
  height: auto;
}

.komga-reader-spread--double .komga-reader-img--widthShrinkOnly {
  max-width: calc(50% - 2px);
  flex: 0 1 auto;
}

.komga-reader-img--height {
  height: 100%;
  max-height: 100%;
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
  cursor: pointer;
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

.komga-reader-panel {
  position: absolute;
  top: 0;
  right: 0;
  bottom: 0;
  width: min(360px, 92vw);
  z-index: 30;
  display: flex;
  flex-direction: column;
  background: rgb(var(--v-theme-surface));
  color: rgb(var(--v-theme-on-surface));
  box-shadow: -8px 0 28px rgba(0, 0, 0, 0.45);
}

.komga-reader-panel--settings {
  width: min(380px, 94vw);
}

.komga-reader-panel-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 8px 12px;
  border-bottom: 1px solid rgba(128, 128, 128, 0.22);
  flex-shrink: 0;
}

.komga-reader-panel-body {
  flex: 1;
  overflow-y: auto;
}

.komga-fade-enter-active,
.komga-fade-leave-active {
  transition: opacity 0.14s ease;
}
.komga-fade-enter-from,
.komga-fade-leave-to {
  opacity: 0;
}

.komga-slide-next-enter-active,
.komga-slide-next-leave-active,
.komga-slide-prev-enter-active,
.komga-slide-prev-leave-active {
  transition:
    transform 0.16s ease,
    opacity 0.16s ease;
}
.komga-slide-next-enter-from {
  transform: translateX(28px);
  opacity: 0;
}
.komga-slide-next-leave-to {
  transform: translateX(-28px);
  opacity: 0;
}
.komga-slide-prev-enter-from {
  transform: translateX(-28px);
  opacity: 0;
}
.komga-slide-prev-leave-to {
  transform: translateX(28px);
  opacity: 0;
}
</style>
