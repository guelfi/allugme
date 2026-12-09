import { post } from './http'

export type ContactMessage = {
  name: string
  email: string
  subject: string
  message: string
  /** Honeypot anti-bot — deixar vazio. */
  website?: string
}

export function sendContactMessage(payload: ContactMessage) {
  return post<{ message: string }>('/public/contact', payload, { skipAuth: true })
}
