import { Outlet } from 'react-router-dom'
import { PublicFooter } from '../PublicFooter'
import { CookieConsent } from '../CookieConsent'

export function PublicSiteLayout() {
  return (
    <div className="public-site-layout">
      <Outlet />
      <PublicFooter />
      <CookieConsent />
    </div>
  )
}
