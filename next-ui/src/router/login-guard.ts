import type { Router } from 'vue-router'
import { currentUserQuery } from '@/colada/users'
import { useQueryCache } from '@pinia/colada'
import { isApiErrorWithCause } from '@/api/komga-client'
import { redirectToJellyfinLogin } from '@/api/jellyfin'

/**
 * Check if the user is authenticated before navigating to any page.
 * The authentication is cached by Pinia Colada.
 * Redirect to Jellyfin login if not authenticated.
 */
export function useLoginGuard(router: Router) {
  router.beforeEach(async (to) => {
    if (!to.meta.noAuth) {
      const queryCache = useQueryCache()
      const entry = queryCache.ensure(currentUserQuery)
      try {
        const state = await queryCache.refresh(entry)

        const isAuthenticated = !!state.data

        if (!isAuthenticated) {
          redirectToJellyfinLogin()
          return false
        }
      } catch (e) {
        if (isApiErrorWithCause(e) && e.cause.status === 401) {
          redirectToJellyfinLogin()
          return false
        }
        return { name: '/error' }
      }
    }
  })
}
