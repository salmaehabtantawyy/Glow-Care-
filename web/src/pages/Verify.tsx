import { useEffect, useState } from 'react'
import { Link, useLocation } from 'react-router-dom'
import { api, toErrors, type FieldError } from '../api'
import { useI18n } from '../i18n'
import { Errors } from '../ui'

export default function Verify() {
  const { t } = useI18n()
  const token = useLocation().hash.slice(1)
  const [state, setState] = useState<'working' | 'done' | 'failed'>('working')
  const [errors, setErrors] = useState<FieldError[]>([])

  useEffect(() => {
    let current = true
    setState('working')
    api('/verify', { token })
      .then(() => { if (current) setState('done') })
      .catch(e => { if (current) { setErrors(toErrors(e)); setState('failed') } })
    return () => { current = false }
  }, [token])

  return (
    <section className="card">
      <h1 role="status">{t(state === 'working' ? 'verifying' : state === 'done' ? 'verified' : 'verifyFailed')}</h1>
      <Errors errors={errors.map(e => ({ ...e, field: '' }))} />
      {state !== 'working' && <Link className="button" to="/login">{t('login')}</Link>}
    </section>
  )
}
