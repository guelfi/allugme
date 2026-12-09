import { get, post } from './http'

export type BillingPix = {
  transactionId: string
  providerPaymentId: string
  amount: number
  planLabel: string
  status: string
  qrCode?: string | null
  qrCodeBase64?: string | null
  expiresAt?: string | null
}

export type BillingPayment = {
  id: string
  status: string
  amount: number
  expiresAt?: string | null
  paidAt?: string | null
  qrCode?: string | null
  qrCodeBase64?: string | null
}

export type BillingStatus = {
  tenantStatus: string
  plan: string
  amount: number
  trialEndsAt?: string | null
  currentPeriodEndsAt?: string | null
  latestPayment?: BillingPayment | null
}

export function createBillingPix(plan?: 'monthly' | 'yearly'): Promise<BillingPix> {
  return post<BillingPix>('/billing/pix', plan ? { plan } : {})
}

export function getBillingStatus(): Promise<BillingStatus> {
  return get<BillingStatus>('/billing/status')
}
