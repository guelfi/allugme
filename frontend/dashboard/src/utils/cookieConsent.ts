export const OPEN_COOKIE_PREFERENCES_EVENT = 'allugme:open-cookie-preferences'

export function openCookiePreferences() {
  window.dispatchEvent(new CustomEvent(OPEN_COOKIE_PREFERENCES_EVENT))
}
