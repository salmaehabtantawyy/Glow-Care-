import { useState, type FormEvent } from 'react'
import { api, toErrors, type Config, type FieldError, type Role } from '../api'
import { useI18n } from '../i18n'
import { Errors, Field } from '../ui'

const kinds = ['Customer', 'StoreOwner', 'DeliveryPersonnel'] as const
const documents = {
  Customer: [],
  StoreOwner: ['CommercialRegisterOrTaxCard', 'StorePhoto', 'SellingLicense'],
  DeliveryPersonnel: ['NationalIdFront', 'NationalIdBack'],
} as const

export default function Register({ config }: { config: Config }) {
  const { t, lang } = useI18n()
  const [kind, setKind] = useState<Exclude<Role, 'Administrator'>>('Customer')
  const [canDeliverNationwide, setCanDeliverNationwide] = useState(false)
  const [errors, setErrors] = useState<FieldError[]>([])
  const [busy, setBusy] = useState(false)
  const [sentTo, setSentTo] = useState('')
  const [resent, setResent] = useState(false)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    form.set('language', lang)
    const tooLarge = documents[kind].filter(type =>
      form.getAll(type).some(f => f instanceof File && f.size > config.maxDocumentBytes))
    if (tooLarge.length) return setErrors(tooLarge.map(field => ({ field, code: 'file_too_large' })))
    // Empty file inputs submit a nameless file; drop them so the server reports "required".
    for (const type of documents[kind]) {
      const files = form.getAll(type).filter(f => f instanceof File && f.name !== '')
      form.delete(type)
      files.forEach(f => form.append(type, f))
    }
    setBusy(true); setErrors([])
    try {
      if (kind === 'Customer') await api('/register/customer', Object.fromEntries(form))
      else await api(kind === 'StoreOwner' ? '/register/store' : '/register/courier', form)
      setSentTo(String(form.get('email')))
    } catch (e) { setErrors(toErrors(e)) }
    finally { setBusy(false) }
  }

  async function resend() {
    try { await api('/resend-verification', { email: sentTo }); setResent(true) }
    catch (e) { setErrors(toErrors(e)) }
  }

  if (sentTo) return (
    <section className="card">
      <h1>{t('checkEmail')}</h1>
      <p>{t('checkEmailBody', { email: sentTo })}</p>
      <button className="secondary" onClick={resend}>{t('resend')}</button>
      {resent && <p role="status">{t('resent')}</p>}
      <Errors errors={errors} />
    </section>
  )

  return (
    <section className="card">
      <h1>{t('register')}</h1>
      <div className="tabs">
        {kinds.map(k => (
          <button key={k} type="button" aria-pressed={kind === k} onClick={() => { setKind(k); setErrors([]) }}>{t(k)}</button>
        ))}
      </div>
      <form onSubmit={submit} noValidate>
        <Field label={t('name')} name="name" autoComplete="name" errors={errors} />
        <Field label={t('email')} name="email" type="email" autoComplete="email" dir="ltr" errors={errors} />
        <Field label={t('password')} name="password" type="password" autoComplete="new-password" errors={errors}
          hint={t('passwordHint', { n: config.minPasswordLength })} />
        {kind === 'StoreOwner' && <Field label={t('storeName')} name="storeName" errors={errors} />}
        {kind === 'DeliveryPersonnel' && <>
          <div className="field">
            <label htmlFor="canDeliverNationwide">{t('deliveryCoverage')}</label>
            <select id="canDeliverNationwide" name="canDeliverNationwide"
              value={String(canDeliverNationwide)}
              onChange={event => setCanDeliverNationwide(event.target.value === 'true')}>
              <option value="false">{t('localDeliveryOnly')}</option>
              <option value="true">{t('nationwideDelivery')}</option>
            </select>
          </div>
          {!canDeliverNationwide && <div className="field">
            <label htmlFor="workingArea">{t('workingArea')}</label>
            <select id="workingArea" name="workingArea" defaultValue="">
              <option value="" disabled>{t('chooseArea')}</option>
              {config.areas.map(a => <option key={a.code} value={a.code}>{a[lang]}</option>)}
            </select>
            <Errors errors={errors} field="workingArea" />
          </div>}
          <Field label={t('deliveryAddress')} name="deliveryAddress" autoComplete="street-address" errors={errors} />
          <div className="field">
            <label htmlFor="vehicleDetails">{t('vehicleDetails')}</label>
            <textarea id="vehicleDetails" name="vehicleDetails" rows={3} />
            <Errors errors={errors} field="vehicleDetails" />
          </div>
        </>}
        {documents[kind].map(type => (
          <Field key={type} label={t(type)} name={type} type="file" accept=".pdf,.jpg,.jpeg,.png"
            multiple errors={errors}
            hint={t('fileHint', { n: Math.round(config.maxDocumentBytes / 1048576) })} />
        ))}
        <Errors errors={errors} />
        <button disabled={busy}>{busy ? t('working') : t('submit')}</button>
      </form>
    </section>
  )
}
