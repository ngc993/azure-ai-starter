export const chatSettingsEvent = 'workspace:chat-settings-updated'

export function notifyChatSettingsChanged() {
  window.dispatchEvent(new Event(chatSettingsEvent))
  try { localStorage.setItem(chatSettingsEvent, String(Date.now())) } catch { /* Focus refresh remains available. */ }
}
