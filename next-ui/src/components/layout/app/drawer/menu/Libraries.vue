<template>
  <v-list-item
    :title="librariesTitle"
    prepend-icon="i-mdi:bookshelf"
    to="/libraries/pinned"
  >
    <KTooltip
      v-if="rail"
      activator="parent"
      location="end"
      :text="librariesTitle"
    />

    <template
      v-if="!rail"
      #append
    >
      <div class="d-flex align-center">
        <v-icon-btn
          v-if="isAdmin"
          icon="i-mdi:plus"
          variant="text"
          :aria-label="addLibraryLabel"
          @mouseenter="(event: Event) => (createLibraryActivator = event.currentTarget as Element)"
          @click.prevent="openCreateLibrary"
        />
        <v-icon-btn
          :id="id"
          icon="i-mdi:dots-vertical"
          variant="text"
          :aria-label="
            $formatMessage({
              description: 'Libraries menu button: aria label',
              defaultMessage: 'libraries menu',
              id: 'hJEc5M',
            })
          "
          @click.prevent="bottomSheet = true"
        />
      </div>
      <LibraryMenuSheetLibraries
        v-model="bottomSheet"
        :activator="`#${id}`"
      />
    </template>
  </v-list-item>

  <LayoutAppDrawerMenuLibraryItem
    v-for="library in pinned"
    :key="library.id"
    :library="library"
    :rail="rail"
  />

  <template v-if="unpinned.length > 0">
    <template v-if="rail">
      <v-divider class="my-1" />
      <LayoutAppDrawerMenuLibraryItem
        v-for="library in unpinned"
        :key="library.id"
        :library="library"
        :rail="true"
      />
    </template>

    <v-list-group
      v-else
      value="Unpinned"
    >
      <template #activator="{ props }">
        <v-list-item
          v-bind="props"
          prepend-icon="blank"
          :title="
            $formatMessage({
              description: 'Drawer menu for Unpinned libraries',
              defaultMessage: 'More',
              id: 'XDV3Si',
            })
          "
        />
      </template>

      <LayoutAppDrawerMenuLibraryItem
        v-for="library in unpinned"
        :key="library.id"
        :library="library"
      />
    </v-list-group>
  </template>

  <template v-if="rail && isAdmin">
    <v-divider class="my-1" />
    <v-list-item
      prepend-icon="i-mdi:plus-box-outline"
      :title="addLibraryLabel"
      @mouseenter="(event: Event) => (createLibraryActivator = event.currentTarget as Element)"
      @click.prevent="openCreateLibrary"
    >
      <KTooltip
        activator="parent"
        location="end"
        :text="addLibraryLabel"
      />
    </v-list-item>
  </template>
</template>

<script setup lang="ts">
import { useIntl } from 'vue-intl'
import { useCurrentUser } from '@/colada/users'
import { useUserLibraries } from '@/composables/libraries'
import { useCreateLibraryDialog } from '@/composables/library/useCreateLibraryDialog'

defineProps<{
  rail?: boolean
}>()

const intl = useIntl()
const { isAdmin } = useCurrentUser()
const { unpinned, pinned, refresh } = useUserLibraries()
const { activator: createLibraryActivator, prepareDialog: prepareCreateLibrary } =
  useCreateLibraryDialog()

const librariesTitle = computed(() =>
  intl.formatMessage({
    description: 'Drawer menu for Libraries',
    defaultMessage: 'Libraries',
    id: 'eyYZUe',
  }),
)

const addLibraryLabel = computed(() =>
  intl.formatMessage({
    description: 'Libraries menu: add library button aria label',
    defaultMessage: 'Add library',
    id: 'HDuEgh',
  }),
)

function openCreateLibrary() {
  prepareCreateLibrary()
}

const id = useId()
const bottomSheet = ref(false)

// ensure freshness, especially if libraries have been reordered
void refresh()
</script>
