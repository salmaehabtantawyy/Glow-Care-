import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, toErrors, type FieldError, type Me } from '../api'
import { useI18n } from '../i18n'
import { Errors, Field } from '../ui'

export default function Login({ onLogin, adminOnly = false }: { onLogin: (me: Me) => void; adminOnly?: boolean }) {
  const { t } = useI18n()
  const navigate = useNavigate()
  const [email, setEmail] = useState('')
  const [errors, setErrors] = useState<FieldError[]>([])
  const [busy, setBusy] = useState(false)
  const [resent, setResent] = useState(false)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const password = new FormData(event.currentTarget).get('password')
    setBusy(true); setErrors([]); setResent(false)
    try {
      const me = await api<Me>('/login', { email, password })
      if (adminOnly && me.role !== 'Administrator') {
        await api('/logout', {})
        setErrors([{ field: '', code: 'admin_only' }])
        return
      }
      onLogin(me)
      navigate(adminOnly ? '/admin' : me.role === 'Administrator' ? '/admin' : me.role === 'Customer' ? '/shop' : '/account')
    } catch (e) { setErrors(toErrors(e)) }
    finally { setBusy(false) }
  }

  async function resend() {
    try { await api('/resend-verification', { email }); setErrors([]); setResent(true) }
    catch (e) { setErrors(toErrors(e)) }
  }

  return (
    <section className="card">
      <h1>{adminOnly ? t('adminLogin') : t('login')}</h1>
      {adminOnly && <p>{t('adminLoginDescription')}</p>}
      <form onSubmit={submit} noValidate>
        <Field label={t('email')} name="email" type="email" autoComplete="email" dir="ltr" errors={errors}
          value={email} onChange={e => setEmail(e.target.value)} />
        <Field label={t('password')} name="password" type="password" autoComplete="current-password" errors={errors} />
        <Errors errors={errors} />
        <button disabled={busy}>{busy ? t('working') : t('login')}</button>
      </form>
      {errors.some(e => e.code === 'email_not_verified') && <button className="secondary" onClick={resend}>{t('resend')}</button>}
      {resent && <p role="status">{t('resent')}</p>}
      {!adminOnly && <p className="admin-login-link"><Link to="/admin/login">{t('adminLogin')}</Link></p>}
    </section>
  )
}
