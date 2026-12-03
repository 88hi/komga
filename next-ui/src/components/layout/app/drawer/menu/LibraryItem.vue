<template>
  <v-list-item
    :title="library.name"
    :to="`/libraries/${library.id}`"
    :prepend-icon="rail ? undefined : 'blank'"
  >
    <KTooltip
      v-if="rail"
      activator="parent"
      location="end"
      :text="library.name"
    />

    <template
      v-if="rail"
      #prepend
    >
      <v-avatar
        size="28"
        rounded="lg"
        :color="library.unavailable ? 'error' : 'surface-variant'"
        class="text-caption font-weight-bold"
      >
        {{ libraryInitial }}
      </v-avatar>
    </template>

    <template
      v-if="library.unavailable && !rail"
      #subtitle
    >
      <span class="text-error">{{
        $formatMessage({
          description: 'Library list item subtitle: unavailable',
          defaultMessage: 'Unavailable',
          id: '5rziSG',
        })
      }}</span>
    </template>

    <template
      v-if="!rail"
      #append
    >
      <v-icon-btn
        v-if="isAdmin"
        :id="`${id}${library.id}`"
        icon="i-mdi:dots-vertical"
        variant="text"
        :aria-label="
          $formatMessage({
            description: 'Library menu button: aria label',
            defaultMessage: 'library menu',
            id: '3gimvl',
          })
        "
        @click.prevent="bottomSheet = true"
      />
      <LibraryMenuSheet
        v-model="bottomSheet"
        :activator="`#${id}${library.id}`"
        :library="library"
      />
    </template>
  </v-list-item>
</template>

<script setup lang="ts">
import { useCurrentUser } from '@/colada/users'
import type { LibraryDto } from '@/generated/openapi'

const props = defineProps<{
  library: LibraryDto
  rail?: boolean
}>()

const { isAdmin } = useCurrentUser()
const id = useId()

const bottomSheet = ref(false)
const libraryInitial = computed(() => Array.from(props.library.name.trim())[0]?.toUpperCase() ?? 'L')
</script>
