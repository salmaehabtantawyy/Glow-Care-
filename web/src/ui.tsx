import type { InputHTMLAttributes } from 'react'
import type { FieldError } from './api'
import { useI18n } from './i18n'

export function Errors({ errors, field = '' }: { errors: FieldError[]; field?: string }) {
  const { errorText } = useI18n()
  const mine = errors.filter(e => e.field === field)
  if (mine.length === 0) return null
  return <div className="error" role="alert">{mine.map(e => <div key={e.code}>{errorText(e.code)}</div>)}</div>
}

export function Field({ label, name, errors, hint, ...input }:
  { label: string; name: string; errors: FieldError[]; hint?: string } & InputHTMLAttributes<HTMLInputElement>) {
  return (
    <div className="field">
      <label htmlFor={name}>{label}</label>
      <input id={name} name={name} aria-invalid={errors.some(e => e.field === name)} {...input} />
      {hint && <small>{hint}</small>}
      <Errors errors={errors} field={name} />
    </div>
  )
}
