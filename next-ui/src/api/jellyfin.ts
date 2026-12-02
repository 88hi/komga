export function getJellyfinToken(): string | undefined {
  if (typeof window === 'undefined') return undefined
  try {
    const raw = window.localStorage.getItem('jellyfin_credentials')
    if (!raw) return undefined
    const parsed = JSON.parse(raw) as { Servers?: Array<{ AccessToken?: string }> }
    const server = parsed.Servers?.find((s) => Boolean(s?.AccessToken))
    return server?.AccessToken || undefined
  } catch {
    return undefined
  }
}

export function redirectToJellyfinLogin(): void {
  if (typeof window === 'undefined' || import.meta.env.MODE === 'test') return
  const target = window.top ?? window
  target.location.href = '/web/'
}
