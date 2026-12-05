import { storeToRefs } from 'pinia'
import { type DialogResult, useDialogsStore } from '@/stores/dialogs'
import { useIntl } from 'vue-intl'
import { useDisplay } from 'vuetify/framework'
import { useMessagesStore } from '@/stores/messages'
import { commonMessages } from '@/utils/i18n/common-messages'
import { komgaGetReadListById, type BookDto, type ReadListDto } from '@/generated/openapi'
import { useUpdateReadList } from '@/colada/readlists'
import { pick } from '@/functions/object'

export function useRemoveFromReadList() {
  const { confirm: dialogConfirm } = storeToRefs(useDialogsStore())
  const intl = useIntl()
  const display = useDisplay()
  const messagesStore = useMessagesStore()

  const { mutateAsync: mutateUpdate } = useUpdateReadList()

  const prepareDialog = async (
    entities: BookDto[],
    readListId: string,
    callback: () => void = () => {},
  ) => {
    const idsToRemove = entities.map((it) => it.id)
    let loadedReadList: ReadListDto | undefined

    dialogConfirm.value.activator = undefined
    dialogConfirm.value.dialogProps = {
      shown: true,
      title: intl.formatMessage({
        description: 'Remove from read list dialog: title',
        defaultMessage: 'Remove from read list',
        id: '69jd/r',
      }),
      subtitle: '',
      maxWidth: 600,
      mode: 'click',
      color: 'error',
      okText: intl.formatMessage({
        description: 'Remove from read list dialog: confirm button',
        defaultMessage: 'Remove',
        id: 'lu0qxx',
      }),
      closeOnSave: true,
      fullscreen: display.xs.value,
    }
    dialogConfirm.value.slotWarning = {
      component: markRaw(
        h(
          'div',
          intl.formatMessage(
            {
              description: 'Remove from read list dialog: warning',
              defaultMessage: `{count, plural,
one {# book}
other {# books}
} will be removed`,
              id: 'tEA65+',
            },
            {
              count: entities.length,
            },
          ),
        ),
      ),
      props: {},
    }

    const loadPromise = komgaGetReadListById({ path: { id: readListId } })
      .then((rl) => {
        loadedReadList = rl
        if (rl?.name) {
          dialogConfirm.value.dialogProps.subtitle = rl.name
        }
        return rl
      })
      .catch(() => undefined)

    dialogConfirm.value.callback = (result: DialogResult) => {
      if (result === 'confirm') {
        void (async () => {
          try {
            const rl = loadedReadList ?? (await loadPromise)
            if (!rl) return

            const updateDto = pick(rl, 'bookIds')
            updateDto.bookIds = updateDto.bookIds.filter((it) => !idsToRemove.includes(it))

            await mutateUpdate({ readListId, data: updateDto })
            messagesStore.messages.push({
              message: intl.formatMessage(
                {
                  description: 'Snackbar notification shown upon successful readlist update',
                  defaultMessage: `{count, plural,
one {# book}
other {# books}
} removed from read list: {readlist}`,
                  id: 'tFx9of',
                },
                {
                  readlist: rl.name,
                  count: entities.length,
                },
              ),
            })
          } catch (error) {
            const err = error as { cause?: { message?: string } }
            messagesStore.messages.push(err?.cause?.message ?? commonMessages.networkError)
          }
        })()
      }

      callback()
    }

    await loadPromise
  }

  const activatorRef = computed({
    get: () => dialogConfirm.value.activator,
    set: (val) => (dialogConfirm.value.activator = val),
  })

  function showDialog() {
    dialogConfirm.value.dialogProps.shown = true
  }

  return {
    prepareDialog: prepareDialog,
    activator: activatorRef,
    showDialog: showDialog,
  }
}
