type JellyfinStoredServer = {
  AccessToken?: string
  ManualAddress?: string
  LocalAddress?: string
  RemoteAddress?: string
  DateLastAccessed?: number
}

export function getJellyfinToken(): string | undefined {
  if (typeof window === 'undefined') return undefined
  try {
    const raw = window.localStorage.getItem('jellyfin_credentials')
    if (!raw) return undefined
    const parsed = JSON.parse(raw) as { Servers?: JellyfinStoredServer[] }
    const servers = (parsed.Servers ?? []).filter((s) => Boolean(s?.AccessToken))
    if (servers.length === 0) return undefined

    const origin = window.location.origin.toLowerCase()
    const matching = servers.find((s) =>
      [s.ManualAddress, s.LocalAddress, s.RemoteAddress].some(
        (addr) => typeof addr === 'string' && addr.toLowerCase().startsWith(origin),
      ),
    )
    if (matching?.AccessToken) return matching.AccessToken

    servers.sort((a, b) => (b.DateLastAccessed ?? 0) - (a.DateLastAccessed ?? 0))
    return servers[0]?.AccessToken || undefined
  } catch {
    return undefined
  }
}

export function redirectToJellyfinLogin(): void {
  if (typeof window === 'undefined' || import.meta.env.MODE === 'test') return
  const target = window.top ?? window
  target.location.href = '/web/'
}
