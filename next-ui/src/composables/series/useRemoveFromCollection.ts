import { storeToRefs } from 'pinia'
import { type DialogResult, useDialogsStore } from '@/stores/dialogs'
import { useIntl } from 'vue-intl'
import { useDisplay } from 'vuetify/framework'
import { useMessagesStore } from '@/stores/messages'
import { commonMessages } from '@/utils/i18n/common-messages'
import { komgaGetCollectionById, type CollectionDto } from '@/generated/openapi'
import { useUpdateCollection } from '@/colada/collections'
import { pick } from '@/functions/object'

export function useRemoveFromCollection() {
  const { confirm: dialogConfirm } = storeToRefs(useDialogsStore())
  const intl = useIntl()
  const display = useDisplay()
  const messagesStore = useMessagesStore()

  const { mutateAsync: mutateUpdate } = useUpdateCollection()

  const prepareDialog = async (
    seriesIds: string[],
    collectionId: string,
    callback: () => void = () => {},
  ) => {
    let loadedCollection: CollectionDto | undefined

    dialogConfirm.value.activator = undefined
    dialogConfirm.value.dialogProps = {
      shown: true,
      title: intl.formatMessage({
        description: 'Remove from collection dialog: title',
        defaultMessage: 'Remove from collection',
        id: 'tc55Tn',
      }),
      subtitle: '',
      maxWidth: 600,
      mode: 'checkbox',
      color: 'primary',
      okText: intl.formatMessage({
        description: 'Remove from collection dialog: confirm button',
        defaultMessage: 'Remove',
        id: '98Q8V7',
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
              description: 'Remove from collection dialog: warning',
              defaultMessage: `{count, plural,
one {# series}
other {# series}
} will be removed`,
              id: 'yvQfma',
            },
            {
              count: seriesIds.length,
            },
          ),
        ),
      ),
      props: {},
    }

    const loadPromise = komgaGetCollectionById({ path: { id: collectionId } })
      .then((col) => {
        loadedCollection = col
        if (col?.name) {
          dialogConfirm.value.dialogProps.subtitle = col.name
        }
        return col
      })
      .catch(() => undefined)

    dialogConfirm.value.callback = (result: DialogResult) => {
      if (result === 'confirm') {
        void (async () => {
          try {
            const col = loadedCollection ?? (await loadPromise)
            if (!col) return

            const updateDto = pick(col, 'seriesIds')
            updateDto.seriesIds = updateDto.seriesIds.filter((it) => !seriesIds.includes(it))

            if (updateDto.seriesIds.length > 0) {
              await mutateUpdate({ collectionId: collectionId, data: updateDto })
              messagesStore.messages.push({
                message: intl.formatMessage(
                  {
                    description: 'Snackbar notification shown upon successful collection update',
                    defaultMessage: `{count, plural,
one {# series}
other {# series}
} removed from collection: {collection}`,
                    id: 'FX2bI8',
                  },
                  {
                    collection: col.name,
                    count: seriesIds.length,
                  },
                ),
              })
            } else {
              messagesStore.messages.push(
                intl.formatMessage({
                  description: 'Snackbar notification shown upon failed collection update',
                  defaultMessage: 'Collection must contain at least one series',
                  id: '90k6a7',
                }),
              )
            }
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
