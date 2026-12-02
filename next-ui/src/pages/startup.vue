<template>
  <v-container max-width="550px">
    <v-row class="justify-center">
      <v-col>
        <v-img
          src="@/assets/logo.svg"
          width="500"
          height="500"
        />
      </v-col>
    </v-row>
    <v-row>
      <v-col>
        <v-progress-linear
          indeterminate
          color="primary"
        />
      </v-col>
    </v-row>
  </v-container>
</template>

<script lang="ts" setup>
import { useCurrentUser } from '@/colada/users'
import { redirectToJellyfinLogin } from '@/api/jellyfin'

definePage({ alias: '/next' })

async function checkAuthenticated() {
  const router = useRouter()
  const route = useRoute()
  const { data, error, refresh } = useCurrentUser()

  await refresh()
  if (data.value) {
    await nextTick()
    if (route.query.redirect) {
      void router.push(route.query.redirect.toString())
    } else {
      void router.push('/')
    }
  } else if (error.value) {
    redirectToJellyfinLogin()
  }
}

onMounted(() => checkAuthenticated())
</script>

<route lang="yaml">
meta:
  layout: single
  noAuth: true
</route>
