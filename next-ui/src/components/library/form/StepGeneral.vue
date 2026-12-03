<template>
  <v-container fluid>
    <v-row>
      <v-col>
        <v-text-field
          ref="fieldNameRef"
          v-model="model.name"
          :rules="[rules.required()]"
          :label="
            $formatMessage({
              description: 'Form add/edit library: General - library name',
              defaultMessage: 'Library name',
              id: 's1nzhU',
            })
          "
        />
      </v-col>
    </v-row>

    <v-row>
      <v-col>
        <v-select
          v-model="posterMode"
          :items="posterModeOptions"
          :label="
            $formatMessage({
              description: 'Form add/edit library: General - poster mode',
              defaultMessage: 'Book Poster Mode', id: '+dUAnh',
            })
          "
        />
      </v-col>
    </v-row>

    <v-row>
      <v-col>
        <v-select
          v-model="scanDepth"
          :items="scanDepthOptions"
          :label="
            $formatMessage({
              description: 'Form add/edit library: General - folder depth mode',
              defaultMessage: 'Book Folder Level',
              id: 'kM1Ok1',
            })
          "
          :hint="
            $formatMessage({
              description: 'Form add/edit library: General - folder depth hint',
              defaultMessage:
                'Level 1: Root / Series / files; Level 2: Root / Category / Series / files',
              id: 'yYxJIV',
            })
          "
          persistent-hint
        />
      </v-col>
    </v-row>

    <v-row
      class="align-baseline"
      density="comfortable"
    >
      <v-col>
        <v-text-field
          ref="fieldRootRef"
          v-model="model.root"
          :rules="[rules.required()]"
          :label="
            $formatMessage({
              description: 'Form add/edit library: General - root directory',
              defaultMessage: 'Root directory',
              id: 'afXGQS',
            })
          "
        />
      </v-col>
      <v-col cols="auto">
        <v-btn
          :id="id"
          :text="
            $formatMessage({
              description: 'Form add/edit library: General - root folder browse button',
              defaultMessage: 'Browse',
              id: 'E1kQun',
            })
          "
        />
      </v-col>
      <v-col
        v-if="model.root"
        cols="auto"
      >
        <v-btn
          variant="tonal"
          prepend-icon="i-mdi:plus"
          :text="
            $formatMessage({
              description: 'Form add/edit library: General - add folder to list',
              defaultMessage: 'Add',
              id: 'BbpcFN',
            })
          "
          @click="addRootPath(model.root)"
        />
      </v-col>
    </v-row>

    <v-row v-if="extraRoots.length > 0">
      <v-col>
        <div class="text-caption text-medium-emphasis mb-1">
          {{
            $formatMessage({
              description: 'Form add/edit library: General - multi folder hint',
              defaultMessage: 'Added folders (you can add multiple folders):', id: 'zeOIKQ',
            })
          }}
        </div>
        <div class="d-flex flex-wrap ga-2">
          <v-chip
            v-for="r in extraRoots"
            :key="r"
            closable
            size="small"
            @click:close="removeRootPath(r)"
          >
            {{ r }}
          </v-chip>
        </div>
      </v-col>
    </v-row>

    <v-row>
      <v-col>
        <v-select
          v-model="readingMode"
          :items="readingModeOptions"
          :label="
            $formatMessage({
              description: 'Form add/edit library: General - default reading mode',
              defaultMessage: 'Reading Mode', id: 'X4G0hn',
            })
          "
        />
      </v-col>
    </v-row>

    <v-row>
      <v-col>
        <v-alert
          type="info"
          variant="tonal"
        >
          <template #text>
            <FormattedMessage
              :message-descriptor="{
                description: 'Form add/edit library: General - root directory guideline',
                defaultMessage:
                  'When configuring your library on a removable drive or shared network mount (like NFS), do not point the root directory directly to the root of the drive (e.g., <code>E:\\</code> or <code>/mnt/media/</code>).<br></br><br></br>To prevent data loss, please create a dedicated subdirectory for your files (e.g., <code>E:\\ebooks\\</code> or <code>/mnt/media/ebooks/</code>) and select that as your library root.',
                id: 'QWjkQT',
              }"
            >
              <template #code="Content">
                <code class="bg-grey-lighten-3 px-1 rounded">
                  <component :is="Content" />
                </code>
              </template>
              <template #br>
                <br />
              </template>
            </FormattedMessage>
          </template>
        </v-alert>
      </v-col>
    </v-row>
  </v-container>

  <DialogConfirmEdit
    v-model:record="pickedPath"
    :title="
      $formatMessage({
        description: 'Form add/edit library: General - root directory selection dialog title',
        defaultMessage: 'Library root directory',
        id: 'CJaS7j',
      })
    "
    :ok-text="
      $formatMessage({
        description:
          'Form add/edit library: General - root directory selection dialog confirmation button label',
        defaultMessage: 'Ok',
        id: 'laWvMU',
      })
    "
    max-width="600"
    close-on-save
    scrollable
    :fullscreen="display.xs.value"
    :activator="`#${id}`"
    @update:record="onDirectoryPicked"
  >
    <template #text="{ proxyModel }">
      <RemoteFileList v-model="proxyModel.value as string" />
    </template>
  </DialogConfirmEdit>
</template>

<script setup lang="ts">
import RemoteFileList from '@/components/RemoteFileList.vue'
import { useDisplay, useRules } from 'vuetify'
import { useIntl } from 'vue-intl'
import type { LibraryCreationDto } from '@/generated/openapi'
import { VTextField } from 'vuetify/components'

const display = useDisplay()
const rules = useRules()
const intl = useIntl()

const id = useId()

const fieldNameRef = ref<InstanceType<typeof VTextField> | null>(null)
const fieldRootRef = ref<InstanceType<typeof VTextField> | null>(null)

type LibraryCreationGeneral = Pick<LibraryCreationDto, 'name' | 'root'> & {
  roots?: string[]
  scanDepth?: number
  posterMode?: string
  readingMode?: string
}

const model = defineModel<LibraryCreationGeneral>({ required: true })

const pickedPath = computed({
  get: () => model.value.root,
  set: (val: string) => {
    model.value.root = val
  },
})

const scanDepth = computed({
  get: () => model.value.scanDepth ?? 1,
  set: (val: number) => {
    model.value.scanDepth = val
  },
})

const posterMode = computed({
  get: () => model.value.posterMode ?? 'FIRST_BOOK',
  set: (val: string) => {
    model.value.posterMode = val
  },
})

const readingMode = computed({
  get: () => model.value.readingMode ?? 'FOLLOW_GLOBAL',
  set: (val: string) => {
    model.value.readingMode = val
  },
})

const posterModeOptions = computed(() => [
  {
    value: 'FIRST_BOOK',
    title: intl.formatMessage({
      description: 'Library poster mode: reuse first book',
      defaultMessage: 'Reference 1st book poster (fast scan)', id: '7+MBhW',
    }),
  },
  {
    value: 'OWN_FIRST_PAGE',
    title: intl.formatMessage({
      description: 'Library poster mode: own first image',
      defaultMessage: 'Use each book first image as poster', id: 'v0WvrO',
    }),
  },
])

const readingModeOptions = computed(() => [
  {
    value: 'FOLLOW_GLOBAL',
    title: intl.formatMessage({
      description: 'Library reading mode: follow reader global settings',
      defaultMessage: 'Follow reader global settings', id: 'KQqaEi',
    }),
  },
  {
    value: 'WEBTOON',
    title: intl.formatMessage({
      description: 'Library reading mode: webtoon vertical scroll',
      defaultMessage: 'Webtoon (Vertical Scroll)', id: 'cJ3JpC',
    }),
  },
  {
    value: 'LTR',
    title: intl.formatMessage({
      description: 'Library reading mode: left to right',
      defaultMessage: 'Left to Right (LTR)', id: '0XZV6E',
    }),
  },
  {
    value: 'RTL',
    title: intl.formatMessage({
      description: 'Library reading mode: right to left',
      defaultMessage: 'Right to Left (RTL)', id: 'Z+C2A5',
    }),
  },
  {
    value: 'DOUBLE_LTR',
    title: intl.formatMessage({
      description: 'Library reading mode: double page LTR',
      defaultMessage: 'Double Page (LTR)', id: 'SnWaiq',
    }),
  },
  {
    value: 'DOUBLE_RTL',
    title: intl.formatMessage({
      description: 'Library reading mode: double page RTL',
      defaultMessage: 'Double Page (RTL)', id: 'WMtxCA',
    }),
  },
])

const scanDepthOptions = computed(() => [
  {
    value: 1,
    title: intl.formatMessage({
      description: 'Library folder depth level 1',
      defaultMessage: 'Level 1 folder (Root / Series / files)',
      id: 'S63snj',
    }),
  },
  {
    value: 2,
    title: intl.formatMessage({
      description: 'Library folder depth level 2',
      defaultMessage: 'Level 2 folder (Root / Category / Series / files)',
      id: 'I7rZNP',
    }),
  },
  {
    value: 0,
    title: intl.formatMessage({
      description: 'Library folder depth auto',
      defaultMessage: 'Auto recursive (all folders with comics)',
      id: 'hZ5t3G',
    }),
  },
])

const extraRoots = computed(() => {
  const list = model.value.roots ?? (model.value.root ? [model.value.root] : [])
  return list.filter((p) => Boolean(p))
})

function addRootPath(path: unknown) {
  if (typeof path !== 'string') return
  const trimmed = path.trim()
  if (!trimmed) return
  if (!model.value.root) {
    model.value.root = trimmed
  }
  const existing = model.value.roots ?? (model.value.root ? [model.value.root] : [])
  if (!existing.includes(trimmed)) {
    model.value.roots = [...existing, trimmed]
  }
}

function removeRootPath(path: string) {
  const remaining = extraRoots.value.filter((r) => r !== path)
  model.value.roots = remaining
  if (model.value.root === path) {
    model.value.root = remaining[0] ?? ''
  }
}

function onDirectoryPicked(val: unknown) {
  if (typeof val !== 'string' || !val.trim()) return
  const trimmed = val.trim()
  if (!model.value.root) {
    model.value.root = trimmed
  }
  addRootPath(trimmed)
  model.value.root = trimmed
}

const emit = defineEmits<{
  'update:errorCount': [errorCount: number]
}>()

watch(
  [() => fieldNameRef.value?.isValid, () => fieldRootRef.value?.isValid],
  ([nameValid, rootValid]) => {
    const fields = [nameValid, rootValid]
    emit('update:errorCount', fields.filter((it) => it === false).length)
  },
)
</script>
