<template>
  <section class="mb-6">
    <div class="d-flex align-center ga-2 px-4 mb-2">
      <RouterLink
        :to="{ name: '/readlist/[id]', params: { id: readList.id } }"
        class="text-title-medium font-weight-medium text-decoration-none text-high-emphasis d-flex align-center ga-2"
      >
        <v-icon
          icon="i-mdi:bookmark-multiple"
          size="small"
          color="primary"
        />
        <span>{{ readList.name }}</span>
      </RouterLink>

      <ChipCount :count="totalCount" />

      <v-spacer />

      <v-btn
        :to="{ name: '/readlist/[id]', params: { id: readList.id } }"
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
      <ReadlistMenuSheet
        v-model="menuOpen"
        :activator="`#${menuId}`"
        :read-list="readList"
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

    <v-container
      v-else-if="books.length > 0"
      fluid
      class="pt-0"
    >
      <v-row density="comfortable">
        <v-col
          v-for="book in books"
          :key="book.id"
          :cols="display.xs.value ? 4 : 'auto'"
        >
          <BookCard
            :stretch-poster="appStore.stretchPoster"
            show-series
            :book="book"
            :width="display.xs.value ? 'auto' : appStore.gridCardWidth"
          />
        </v-col>
      </v-row>
    </v-container>

    <div
      v-else
      class="px-4 py-2 text-body-small text-medium-emphasis"
    >
      该阅读列表暂无书籍
    </div>
  </section>
</template>

<script setup lang="ts">
import { useQuery } from '@pinia/colada'
import { useDisplay } from 'vuetify'
import type { ReadListDto, SearchConditionBook } from '@/generated/openapi'
import { bookListQuery } from '@/colada/books'
import { valuesToConditions } from '@/functions/filter'
import { PageRequest, type Sort } from '@/types/PageRequest'
import { useAppStore } from '@/stores/app'
import { BrowsingContextKey, pushBrowsingContext } from '@/functions/browsing-context'
import ChipCount from '@/components/ChipCount.vue'

const props = defineProps<{
  readList: ReadListDto
}>()

const parentContext = inject(BrowsingContextKey, undefined)
provide(
  BrowsingContextKey,
  computed(() =>
    pushBrowsingContext(toValue(parentContext), {
      type: 'readList',
      id: props.readList.id,
    }),
  ),
)

const display = useDisplay()
const appStore = useAppStore()
const menuId = useId()
const menuOpen = ref(false)

const sortActive = computed<Sort[]>(() =>
  props.readList.ordered
    ? [{ key: 'readList.number', order: 'asc' }]
    : [{ key: 'metadata.releaseDate', order: 'asc' }],
)

const { data, isPending } = useQuery(() => ({
  ...bookListQuery({
    search: {
      condition: {
        allOf: [valuesToConditions([props.readList.id], 'readListId')] as SearchConditionBook[],
      },
    },
    pageRequest: PageRequest.FromPageSize('unpaged', 0, sortActive.value),
  }),
}))

const books = computed(() => data.value?.content ?? [])
const totalCount = computed(() => data.value?.totalElements ?? props.readList.bookIds.length)
</script>
