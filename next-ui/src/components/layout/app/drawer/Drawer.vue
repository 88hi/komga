<template>
  <!--  disable-route-watcher is needed, else the drawer closes when the route query params are updated when the filters change -->
  <v-navigation-drawer
    v-model="drawerModel"
    :rail="isRail"
    :rail-width="64"
    :disable-route-watcher="appStore.reorderLibraries"
  >
    <v-slide-x-transition hide-on-leave>
      <ReorderLibraries v-if="appStore.reorderLibraries" />
    </v-slide-x-transition>

    <template #prepend>
      <LayoutAppDrawerHeader />
    </template>

    <LayoutAppDrawerMenu
      v-if="!appStore.reorderLibraries"
      :rail="isRail"
    />

    <template #append>
      <LayoutAppDrawerFooter :rail="isRail" />
    </template>
  </v-navigation-drawer>
</template>

<script setup lang="ts">
import { useDisplay } from 'vuetify'
import { useAppStore } from '@/stores/app'
import ReorderLibraries from '@/components/layout/app/drawer/ReorderLibraries.vue'

const display = useDisplay()
const appStore = useAppStore()

const isRail = computed(
  () => !display.mobile.value && !appStore.drawer && !appStore.reorderLibraries,
)

const drawerModel = computed({
  get: () => (display.mobile.value ? appStore.drawer : true),
  set: (val: boolean) => {
    if (display.mobile.value) {
      appStore.drawer = val
    }
  },
})
</script>
