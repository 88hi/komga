import { describe, expect, it } from 'vitest'
import { resolveReadingMode } from './reading-mode'

describe('resolveReadingMode', () => {
  const globalFallback = { mode: 'single' as const, direction: 'ltr' as const }

  it('gives highest priority to per-series override adjusted in the reader', () => {
    const resolved = resolveReadingMode({
      seriesOverride: { mode: 'double', direction: 'rtl' },
      libraryReadingMode: 'WEBTOON',
      seriesReadingDirection: 'LEFT_TO_RIGHT',
      globalFallback,
    })

    expect(resolved).toEqual({
      mode: 'double',
      direction: 'rtl',
      source: 'seriesOverride',
    })
  })

  it('prioritizes library reading mode over series metadata and global settings', () => {
    expect(
      resolveReadingMode({
        libraryReadingMode: 'WEBTOON',
        seriesReadingDirection: 'RIGHT_TO_LEFT',
        globalFallback,
      }),
    ).toEqual({
      mode: 'webtoon',
      direction: 'ltr',
      source: 'library',
    })

    expect(
      resolveReadingMode({
        libraryReadingMode: 'DOUBLE_RTL',
        seriesReadingDirection: 'LEFT_TO_RIGHT',
        globalFallback: { mode: 'webtoon', direction: 'ltr' },
      }),
    ).toEqual({
      mode: 'double',
      direction: 'rtl',
      source: 'library',
    })
  })

  it('falls back to series metadata when library is FOLLOW_GLOBAL', () => {
    const resolved = resolveReadingMode({
      libraryReadingMode: 'FOLLOW_GLOBAL',
      seriesReadingDirection: 'RIGHT_TO_LEFT',
      globalFallback: { mode: 'webtoon', direction: 'ltr' },
    })

    expect(resolved).toEqual({
      mode: 'single',
      direction: 'rtl',
      source: 'seriesMeta',
    })
  })

  it('falls back to global settings when neither override, library, nor series metadata is set', () => {
    const resolved = resolveReadingMode({
      libraryReadingMode: 'FOLLOW_GLOBAL',
      seriesReadingDirection: '',
      globalFallback: { mode: 'double', direction: 'ltr' },
    })

    expect(resolved).toEqual({
      mode: 'double',
      direction: 'ltr',
      source: 'global',
    })
  })
})
