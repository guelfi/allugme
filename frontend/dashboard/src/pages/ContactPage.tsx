import { type FormEvent, useState } from 'react'
import { Link } from 'react-router-dom'
import { sendContactMessage } from '../api/contact'
import { AuthCardHeader } from '../components/AuthCardHeader'
import { contactEmail, contactWhatsAppUrl } from '../contact'

export function ContactPage() {
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [subject, setSubject] = useState('')
  const [message, setMessage] = useState('')
  const [website, setWebsite] = useState('')
  const [loading, setLoading] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setLoading(true)
    try {
      await sendContactMessage({
        name: name.trim(),
        email: email.trim(),
        subject: subject.trim(),
        message: message.trim(),
        website,
      })
      setDone(true)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível enviar a mensagem.')
    } finally {
      setLoading(false)
    }
  }

  const bgUrl = `${import.meta.env.BASE_URL}login-buildings.jpg`

  return (
    <div className="login-page" style={{ ['--login-bg-image' as string]: `url(${bgUrl})` }}>
      <form className="login-card card" onSubmit={(e) => void handleSubmit(e)}>
        <AuthCardHeader backTo="/" backLabel="Voltar ao site" />
        <h1 className="register-title-line" style={{ fontSize: '1.25rem', margin: 0 }}>
          Fale conosco
        </h1>
        <p className="muted" style={{ margin: 0 }}>
          Envie sua mensagem para {contactEmail}. Respondemos pelo e-mail informado.
        </p>
        {error && <div className="alert alert-error">{error}</div>}
        {done ? (
          <div className="alert alert-success">
            Mensagem enviada com sucesso! Responderemos em breve no e-mail {email}. Se preferir,
            também atendemos pelo{' '}
            <a href={contactWhatsAppUrl} target="_blank" rel="noopener noreferrer">
              WhatsApp
            </a>
            .
          </div>
        ) : (
          <>
            <label>
              Nome
              <input
                type="text"
                value={name}
                onChange={(e) => setName(e.target.value)}
                required
                minLength={2}
                maxLength={120}
                autoComplete="name"
              />
            </label>
            <label>
              E-mail
              <input
                type="email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                required
                autoComplete="email"
              />
            </label>
            <label>
              Título
              <input
                type="text"
                value={subject}
                onChange={(e) => setSubject(e.target.value)}
                required
                minLength={2}
                maxLength={150}
              />
            </label>
            <label>
              Mensagem
              <textarea
                value={message}
                onChange={(e) => setMessage(e.target.value)}
                required
                minLength={10}
                maxLength={4000}
                rows={6}
              />
            </label>
            <label className="hp-field" aria-hidden="true" tabIndex={-1}>
              Website
              <input
                type="text"
                value={website}
                onChange={(e) => setWebsite(e.target.value)}
                tabIndex={-1}
                autoComplete="off"
              />
            </label>
            <button type="submit" className="btn btn-primary" disabled={loading}>
              {loading ? 'Enviando…' : 'Enviar'}
            </button>
          </>
        )}
        <p className="muted" style={{ textAlign: 'center', marginTop: '0.75rem' }}>
          <Link to="/">Voltar ao site</Link>
        </p>
      </form>
    </div>
  )
}
