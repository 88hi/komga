export type ReaderMode = 'single' | 'double' | 'webtoon'
export type ReaderDirection = 'ltr' | 'rtl'
export type ReadingModeSource = 'seriesOverride' | 'library' | 'seriesMeta' | 'global'

export interface ReadingModePreference {
  mode: ReaderMode
  direction: ReaderDirection
}

export interface ResolvedReadingMode extends ReadingModePreference {
  source: ReadingModeSource
}

export interface ResolveReadingModeInput {
  seriesOverride?: ReadingModePreference | null
  libraryReadingMode?: string | null
  seriesReadingDirection?: string | null
  globalFallback: ReadingModePreference
}

/**
 * Resolves the effective reading mode & direction with strict priority:
 * 1. Per-series override manually adjusted inside the reader page (highest priority)
 * 2. Library default reading mode (takes priority over series metadata & global settings)
 * 3. Series metadata readingDirection (when library is FOLLOW_GLOBAL / unset)
 * 4. Global reader fallback settings
 */
export function resolveReadingMode(input: ResolveReadingModeInput): ResolvedReadingMode {
  const { seriesOverride, libraryReadingMode, seriesReadingDirection, globalFallback } = input

  if (seriesOverride) {
    return {
      mode: seriesOverride.mode,
      direction: seriesOverride.direction,
      source: 'seriesOverride',
    }
  }

  const normalizedLibMode = libraryReadingMode?.trim().toUpperCase()
  if (normalizedLibMode && normalizedLibMode !== 'FOLLOW_GLOBAL') {
    switch (normalizedLibMode) {
      case 'WEBTOON':
        return { mode: 'webtoon', direction: globalFallback.direction, source: 'library' }
      case 'LTR':
        return { mode: 'single', direction: 'ltr', source: 'library' }
      case 'RTL':
        return { mode: 'single', direction: 'rtl', source: 'library' }
      case 'DOUBLE_LTR':
        return { mode: 'double', direction: 'ltr', source: 'library' }
      case 'DOUBLE_RTL':
        return { mode: 'double', direction: 'rtl', source: 'library' }
    }
  }

  const normalizedSeriesDir = seriesReadingDirection?.trim().toUpperCase()
  if (normalizedSeriesDir === 'WEBTOON') {
    return { mode: 'webtoon', direction: globalFallback.direction, source: 'seriesMeta' }
  }
  if (normalizedSeriesDir === 'RIGHT_TO_LEFT') {
    return {
      mode: globalFallback.mode === 'webtoon' ? 'single' : globalFallback.mode,
      direction: 'rtl',
      source: 'seriesMeta',
    }
  }
  if (normalizedSeriesDir === 'LEFT_TO_RIGHT') {
    return {
      mode: globalFallback.mode === 'webtoon' ? 'single' : globalFallback.mode,
      direction: 'ltr',
      source: 'seriesMeta',
    }
  }

  return {
    mode: globalFallback.mode,
    direction: globalFallback.direction,
    source: 'global',
  }
}
