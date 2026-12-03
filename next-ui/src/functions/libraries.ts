import type { LibraryCreationDto, LibraryDto } from '@/generated/openapi'
import { ClientSettingUser, type ClientSettingUserSettings } from '@/types/ClientSettingsUser'

export type LibraryPosterMode = 'FIRST_BOOK' | 'OWN_FIRST_PAGE'
export type LibraryReadingMode =
  | 'FOLLOW_GLOBAL'
  | 'WEBTOON'
  | 'LTR'
  | 'RTL'
  | 'DOUBLE_LTR'
  | 'DOUBLE_RTL'

export function getLibraryDefaults(): LibraryCreationDto & {
  roots?: string[]
  scanDepth?: number
  posterMode?: LibraryPosterMode
  readingMode?: LibraryReadingMode
} {
  return {
    analyzeDimensions: true,
    convertToCbz: false,
    emptyTrashAfterScan: false,
    hashFiles: true,
    hashKoreader: false,
    hashPages: false,
    importBarcodeIsbn: false,
    importComicInfoBook: true,
    importComicInfoCollection: false,
    importComicInfoReadList: false,
    importComicInfoSeries: true,
    importComicInfoSeriesAppendVolume: true,
    importEpubBook: true,
    importEpubSeries: true,
    importLocalArtwork: true,
    importMylarSeries: true,
    name: '',
    oneshotsDirectory: '_oneshots',
    posterMode: 'FIRST_BOOK',
    readingMode: 'FOLLOW_GLOBAL',
    repairExtensions: false,
    root: '',
    roots: [],
    scanCbx: true,
    scanDepth: 1,
    scanDirectoryExclusions: ['#recycle', '@eaDir', '@Recycle'],
    scanEpub: true,
    scanForceModifiedTime: false,
    scanInterval: 'EVERY_6H',
    scanOnStartup: false,
    scanPdf: true,
    seriesCover: 'FIRST',
  }
}

export function getUserLibrariesState(
  libraries: LibraryDto[] | undefined,
  userSettings: ClientSettingUserSettings | undefined,
) {
  const userLibraries = userSettings?.[ClientSettingUser.NextUILibraries] ?? {}

  const ordered =
    libraries?.toSorted(
      (a, b) => (userLibraries?.[a.id]?.order || 0) - (userLibraries?.[b.id]?.order || 0),
    ) ?? []
  const pinned = ordered.filter((it) => !userLibraries?.[it.id]?.unpinned) || []
  const unpinned = ordered.filter((it) => userLibraries?.[it.id]?.unpinned) || []
  const anyPinned = pinned.length > 0
  const anyUnpinned = unpinned.length > 0
  const noLibraries = libraries?.length === 0

  return {
    ordered,
    pinned,
    unpinned,
    anyPinned,
    anyUnpinned,
    noLibraries,
  }
}
