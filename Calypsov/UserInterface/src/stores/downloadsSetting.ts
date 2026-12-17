import { ref } from 'vue'
import { defineStore } from 'pinia'
import { getDownloadsSetting, updateDownloadsSetting } from '@/services/encryptionApi'

function toMessage(err: unknown, fallback: string): string {
  return err instanceof Error ? err.message : fallback
}

export const useDownloadsSettingStore = defineStore('downloadsSetting', () => {
  const isIncludeDownloadsContents = ref(false)
  const loading = ref(true)
  /** True while a change is being saved — drives the disabled state on the switch. */
  const saving = ref(false)
  const error = ref<string | null>(null)

  async function fetchDownloadsSetting() {
    loading.value = true
    error.value = null
    try {
      const setting = await getDownloadsSetting()
      isIncludeDownloadsContents.value = setting.isIncludeDownloadsContents
    } catch (err) {
      error.value = toMessage(err, 'Could not load the Downloads folder setting.')
    } finally {
      loading.value = false
    }
  }

  /** Applies the change immediately, rolling back if the save fails. */
  async function setIncludeDownloadsContents(value: boolean) {
    const previous = isIncludeDownloadsContents.value
    isIncludeDownloadsContents.value = value
    saving.value = true
    error.value = null
    try {
      const setting = await updateDownloadsSetting(value)
      isIncludeDownloadsContents.value = setting.isIncludeDownloadsContents
    } catch (err) {
      isIncludeDownloadsContents.value = previous
      error.value = toMessage(err, 'Could not update the Downloads folder setting.')
    } finally {
      saving.value = false
    }
  }

  return { isIncludeDownloadsContents, loading, saving, error, fetchDownloadsSetting, setIncludeDownloadsContents }
})
