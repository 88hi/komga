<template>
  <v-list nav>
    <LayoutAppDrawerMenuLibraries :rail="rail" />
  </v-list>
</template>

<script setup lang="ts">
defineProps<{
  rail?: boolean
}>()
</script>
