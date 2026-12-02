import { createGlobalState } from '@vueuse/core'
import { authErrorEvent } from '@/colada/error-handling'
import { logger } from '@/services/logtape'
import { redirectToJellyfinLogin } from '@/api/jellyfin'

/**
 * Watcher for the authenticated state.
 * Redirects to Jellyfin login when an authentication error happens.
 */
export const useAuthWatcher = createGlobalState(() => {
  watch(authErrorEvent, (newValue) => {
    if (newValue) {
      logger.debug('Auth error detected, redirect to Jellyfin login')
      redirectToJellyfinLogin()
    }
  })
})
