import { useCallback, useEffect, useRef, useState } from 'react'
import { createBillingPix, getBillingStatus, type BillingPix } from '../api/billing'
import { ApiHttpError } from '../api/http'
import { useAuth } from '../contexts/AuthContext'

const POLL_INTERVAL_MS = 8_000

export function PendingPaymentPage() {
  const { user, refreshUser, logout } = useAuth()
  const canPay =
    user?.membershipRole === 'agency_admin' || user?.membershipRole === 'independent_broker'

  const [pix, setPix] = useState<BillingPix | null>(null)
  const [status, setStatus] = useState<string | null>(null)
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)
  const pixRequested = useRef(false)

  const loadCharge = useCallback(async () => {
    setLoading(true)
    setError(null)
    try {
      setPix(await createBillingPix())
    } catch (err) {
      setError(
        err instanceof ApiHttpError && err.status === 403
          ? 'Somente o administrador da conta pode gerar a cobrança Pix.'
          : err instanceof Error
            ? err.message
            : 'Não foi possível gerar o Pix.',
      )
    } finally {
      setLoading(false)
    }
  }, [])

  useEffect(() => {
    if (!canPay || pixRequested.current) return
    pixRequested.current = true
    void loadCharge()
  }, [canPay, loadCharge])

  useEffect(() => {
    let cancelled = false
    const timer = setInterval(async () => {
      try {
        const billing = await getBillingStatus()
        if (cancelled) return
        setStatus(billing.tenantStatus)
        if (billing.latestPayment?.qrCode && !pix) {
          setPix({
            transactionId: billing.latestPayment.id,
            providerPaymentId: '',
            amount: billing.latestPayment.amount,
            planLabel: '',
            status: billing.latestPayment.status,
            qrCode: billing.latestPayment.qrCode,
            qrCodeBase64: billing.latestPayment.qrCodeBase64,
            expiresAt: billing.latestPayment.expiresAt,
          })
        }
        if (billing.tenantStatus === 'active') {
          await refreshUser()
        }
      } catch {
        /* polling best-effort */
      }
    }, POLL_INTERVAL_MS)
    return () => {
      cancelled = true
      clearInterval(timer)
    }
  }, [pix, refreshUser])

  async function handleCopy() {
    if (!pix?.qrCode) return
    try {
      await navigator.clipboard.writeText(pix.qrCode)
      setCopied(true)
      setTimeout(() => setCopied(false), 2500)
    } catch {
      /* clipboard indisponível */
    }
  }

  const paid = status === 'active'

  return (
    <div className="login-page">
      <div className="login-card card register-card" style={{ maxWidth: 480 }}>
        <h1 style={{ fontSize: '1.25rem', margin: 0 }}>Pagamento pendente</h1>
        <p className="muted">
          {user?.tenantName ?? 'Sua conta'} está com a assinatura em aberto. Pague via Pix para
          liberar o acesso — a confirmação é automática.
        </p>

        {error && <div className="alert alert-error">{error}</div>}
        {paid && (
          <div className="alert" style={{ background: '#ecfdf5', color: '#065f46' }}>
            Pagamento confirmado! Liberando seu acesso…
          </div>
        )}

        {!canPay && (
          <div className="alert alert-warning">
            Apenas o administrador da imobiliária pode gerar a cobrança Pix. Peça para ele acessar
            o painel e concluir o pagamento.
          </div>
        )}

        {canPay && !paid && (
          <>
            {loading && <p className="muted">Gerando Pix…</p>}
            {pix?.qrCode && (
              <div className="register-pix">
                {pix.qrCodeBase64 && (
                  <img
                    src={`data:image/png;base64,${pix.qrCodeBase64}`}
                    alt="QR Code Pix para pagamento"
                    width={190}
                    height={190}
                  />
                )}
                <p className="register-pix-amount">
                  R$&nbsp;{pix.amount.toFixed(2).replace('.', ',')}
                </p>
                {pix.planLabel && <p className="muted">{pix.planLabel}</p>}
                <div className="register-pix-copy">
                  <input readOnly value={pix.qrCode} onFocus={(e) => e.target.select()} />
                  <button type="button" className="btn btn-ghost" onClick={() => void handleCopy()}>
                    {copied ? 'Copiado!' : 'Copiar'}
                  </button>
                </div>
                {pix.expiresAt && (
                  <p className="muted register-pix-ref">
                    Válido até {new Date(pix.expiresAt).toLocaleString('pt-BR')}
                  </p>
                )}
                <p className="muted">Assim que o Pix for compensado, o acesso é liberado aqui.</p>
              </div>
            )}
            {!loading && (
              <button type="button" className="btn btn-primary" onClick={() => void loadCharge()}>
                {pix ? 'Gerar novo Pix' : 'Gerar Pix'}
              </button>
            )}
          </>
        )}

        <button type="button" className="btn btn-ghost" onClick={() => void logout()}>
          Sair
        </button>
      </div>
    </div>
  )
}
