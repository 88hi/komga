<template>
  <section class="mb-6">
    <div class="d-flex align-center ga-2 px-4 mb-2">
      <RouterLink
        :to="{ name: '/collection/[id]', params: { id: collection.id } }"
        class="text-title-medium font-weight-medium text-decoration-none text-high-emphasis d-flex align-center ga-2"
      >
        <v-icon
          icon="i-mdi:layers-triple"
          size="small"
          color="primary"
        />
        <span>{{ collection.name }}</span>
      </RouterLink>

      <ChipCount :count="totalCount" />

      <v-spacer />

      <v-btn
        :to="{ name: '/collection/[id]', params: { id: collection.id } }"
        variant="text"
        size="small"
        append-icon="i-mdi:chevron-right"
      >
        全部
      </v-btn>

      <v-icon-btn
        :id="menuId"
        icon="i-mdi:dots-vertical"
        variant="text"
        size="small"
        @click.prevent="menuOpen = true"
      />
      <CollectionMenuSheet
        v-model="menuOpen"
        :activator="`#${menuId}`"
        :collection="collection"
      />
    </div>

    <div
      v-if="isPending"
      class="px-4 py-2 d-flex ga-4 overflow-hidden"
    >
      <v-skeleton-loader
        v-for="n in 4"
        :key="n"
        type="card"
        :width="appStore.gridCardWidth"
      />
    </div>

    <div
      v-else-if="seriesList.length > 0"
      class="px-4 komga-direct-grid"
      :style="gridStyle"
    >
      <SeriesCard
        v-for="series in seriesList"
        :key="series.id"
        :stretch-poster="appStore.stretchPoster"
        :series="series"
        :width="display.xs.value ? 'auto' : appStore.gridCardWidth"
      />
    </div>

    <div
      v-else
      class="px-4 py-2 text-body-small text-medium-emphasis"
    >
      该合集暂无系列
    </div>
  </section>
</template>

<script setup lang="ts">
import { useQuery } from '@pinia/colada'
import { useDisplay } from 'vuetify'
import type { CollectionDto, SearchConditionSeries } from '@/generated/openapi'
import { seriesListQuery } from '@/colada/series'
import { valuesToConditions } from '@/functions/filter'
import { PageRequest, type Sort } from '@/types/PageRequest'
import { useAppStore } from '@/stores/app'
import { BrowsingContextKey, pushBrowsingContext } from '@/functions/browsing-context'
import ChipCount from '@/components/ChipCount.vue'

const props = defineProps<{
  collection: CollectionDto
}>()

const parentContext = inject(BrowsingContextKey, undefined)
provide(
  BrowsingContextKey,
  computed(() =>
    pushBrowsingContext(toValue(parentContext), {
      type: 'collection',
      id: props.collection.id,
    }),
  ),
)

const display = useDisplay()
const appStore = useAppStore()
const menuId = useId()
const menuOpen = ref(false)

const sortActive = computed<Sort[]>(() =>
  props.collection.ordered
    ? [{ key: 'collection.number', order: 'asc' }]
    : [{ key: 'metadata.titleSort', order: 'asc' }],
)

const { data, isPending } = useQuery(() => ({
  ...seriesListQuery({
    search: {
      condition: {
        allOf: [valuesToConditions([props.collection.id], 'collectionId')] as SearchConditionSeries[],
      },
    },
    pageRequest: PageRequest.FromPageSize('unpaged', 0, sortActive.value),
  }),
}))

const seriesList = computed(() => data.value?.content ?? [])
const totalCount = computed(() => data.value?.totalElements ?? props.collection.seriesIds.length)

const gridStyle = computed(() =>
  display.xs.value
    ? { gridTemplateColumns: 'repeat(auto-fill, minmax(120px, 1fr))' }
    : { gridTemplateColumns: `repeat(auto-fill, ${appStore.gridCardWidth}px)` },
)
</script>

<style scoped>
.komga-direct-grid {
  display: grid;
  gap: 16px;
  align-items: start;
}
</style>
