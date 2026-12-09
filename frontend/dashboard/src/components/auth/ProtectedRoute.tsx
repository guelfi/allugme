import { Navigate, Outlet } from 'react-router-dom'
import { useAuth } from '../../contexts/AuthContext'
import { PendingPaymentPage } from '../../pages/PendingPaymentPage'
import { BrokerAvatarGate } from './BrokerAvatarGate'

function isClientUser(user: { role: string; isClient?: boolean } | null): boolean {
  return Boolean(user && (user.role === 'client' || user.isClient))
}

export function ProtectedRoute() {
  const { user, isInitializing } = useAuth()

  if (isInitializing) {
    return (
      <div className="splash">
        <p>Carregando…</p>
      </div>
    )
  }

  if (!user) {
    return <Navigate to="/login" replace />
  }

  if (isClientUser(user)) {
    return <Navigate to="/portal" replace />
  }

  if (user.tenantStatus === 'pending_payment') {
    return <PendingPaymentPage />
  }

  return (
    <BrokerAvatarGate>
      <Outlet />
    </BrokerAvatarGate>
  )
}

export function ClientPortalRoute() {
  const { user, isInitializing } = useAuth()

  if (isInitializing) {
    return (
      <div className="splash">
        <p>Carregando…</p>
      </div>
    )
  }

  if (!user) {
    return <Navigate to="/login" replace />
  }

  if (!isClientUser(user)) {
    return <Navigate to="/painel" replace />
  }

  return <Outlet />
}

export function SaasAdminRoute() {
  const { isSaasAdmin, isInitializing } = useAuth()

  if (isInitializing) {
    return (
      <div className="splash">
        <p>Carregando…</p>
      </div>
    )
  }

  if (!isSaasAdmin) {
    return <Navigate to="/" replace />
  }

  return <Outlet />
}
