import { useCallback, useEffect, useState } from 'react'
import { api, toErrors, type Config, type Complaint, type FieldError, type Registration, type Role, type Approval } from '../api'
import { useI18n, type Key } from '../i18n'
import { Errors } from '../ui'

function Card({ item, config, onDone }: { item: Registration; config: Config; onDone: () => void }) {
  const { t, lang } = useI18n()
  const [reason, setReason] = useState('')
  const [errors, setErrors] = useState<FieldError[]>([])
  const [busy, setBusy] = useState(false)

  async function decide(action: 'approve' | 'reject') {
    setBusy(true); setErrors([])
    try { await api(`/admin/registrations/${item.id}/${action}`, action === 'reject' ? { reason } : {}); onDone() }
    catch (e) { setErrors(toErrors(e)) }
    finally { setBusy(false) }
  }

  return (
    <article className="card">
      <h2>{item.storeName ?? item.name}</h2>
      <dl>
        <dt>{t('accountType')}</dt><dd>{t(item.role)}</dd>
        <dt>{t('name')}</dt><dd>{item.name}</dd>
        <dt>{t('email')}</dt><dd><bdi>{item.email}</bdi></dd>
        {item.workingArea && <><dt>{t('workingArea')}</dt><dd>{config.areas.find(a => a.code === item.workingArea)?.[lang] ?? item.workingArea}</dd></>}
        {item.vehicleDetails && <><dt>{t('vehicleDetails')}</dt><dd>{item.vehicleDetails}</dd></>}
        <dt>{t('registeredOn')}</dt><dd>{new Date(item.createdAt).toLocaleString(lang === 'ar' ? 'ar-EG' : 'en-GB')}</dd>
      </dl>
      <h3>{t('documents')}</h3>
      <ul>
        {item.documents.map(d => (
          <li key={d.id}>{t(d.type)}: <a href={`/api/admin/registrations/${item.id}/documents/${d.id}`} download><bdi>{d.fileName}</bdi></a></li>
        ))}
      </ul>
      <div className="field">
        <label htmlFor={`reason-${item.id}`}>{t('reasonLabel')}</label>
        <textarea id={`reason-${item.id}`} rows={2} value={reason} onChange={e => setReason(e.target.value)} />
        <Errors errors={errors} field="reason" />
      </div>
      <Errors errors={errors} />
      <div className="actions">
        <button disabled={busy} onClick={() => decide('approve')}>{t('approve')}</button>
        <button disabled={busy} className="secondary" onClick={() => decide('reject')}>{t('reject')}</button>
      </div>
    </article>
  )
}

interface ManagedAccount {
  id: string; name: string; email: string; role: Role; approval: Approval
  isSuspended: boolean; suspensionReason: string | null
  documents: { id: string; type: string; fileName: string; expiresAt: string | null }[]
}

function ComplaintCard({ item }: { item: Complaint }) {
  const { t, lang } = useI18n()
  const categoryKey: Record<string, Key> = {
    order: 'complaintOrder',
    store: 'complaintStore',
    delivery: 'complaintDelivery',
    product: 'complaintProduct',
    other: 'complaintOther',
  } as const
  return (
    <article className="card complaint-card">
      <div className="complaint-card-heading">
        <h3>{item.subject}</h3>
      </div>
      <p>{item.details}</p>
      <dl>
        <dt>{t('complaintId')}</dt><dd><bdi>{item.id}</bdi></dd>
        <dt>{t('complaintType')}</dt><dd>{t(categoryKey[item.type] ?? 'complaintOther')}</dd>
        <dt>{t('complaintCustomer')}</dt><dd>{item.customer} (<bdi>{item.email}</bdi>)</dd>
        <dt>{t('complaintChooseOrder')}</dt><dd><bdi>{item.orderId}</bdi></dd>
        {item.productId && <><dt>{t('complaintChooseProduct')}</dt><dd><bdi>{item.productId}</bdi></dd></>}
        <dt>{t('complaintReceived')}</dt><dd>{new Date(item.createdAt).toLocaleString(lang === 'ar' ? 'ar-EG' : 'en-GB')}</dd>
      </dl>
    </article>
  )
}

export default function Admin({ config }: { config: Config }) {
  const { t } = useI18n()
  const [items, setItems] = useState<Registration[] | null>(null)
  const [complaints, setComplaints] = useState<Complaint[] | null>(null)
  const [accounts, setAccounts] = useState<ManagedAccount[] | null>(null)
  const [errors, setErrors] = useState<FieldError[]>([])
  const [category, setCategory] = useState<'stores' | 'delivery' | 'accounts' | 'complaints'>('stores')
  const load = useCallback(() => {
    setErrors([])
    api<Registration[]>('/admin/registrations').then(setItems).catch(e => setErrors(current => [...current, ...toErrors(e)]))
    api<Complaint[]>('/admin/complaints').then(setComplaints).catch(e => setErrors(current => [...current, ...toErrors(e)]))
    api<ManagedAccount[]>('/admin/accounts').then(setAccounts).catch(e => setErrors(current => [...current, ...toErrors(e)]))
  }, [])
  useEffect(load, [load])
  const storeRequests = items?.filter(item => item.role === 'StoreOwner') ?? []
  const deliveryRequests = items?.filter(item => item.role === 'DeliveryPersonnel') ?? []

  async function suspendAccount(account: ManagedAccount) {
    const reason = window.prompt(t('suspensionReason'))
    if (!reason?.trim()) return
    try {
      await api(`/admin/accounts/${account.id}/suspend`, { reason })
      load()
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function reactivateAccount(account: ManagedAccount) {
    try {
      await api(`/admin/accounts/${account.id}/reactivate`, {})
      load()
    } catch (error) { setErrors(toErrors(error)) }
  }

  return (
    <section className="admin-dashboard">
      <div className="heading">
        <h1>{t('adminDashboard')}</h1>
        <button className="secondary" onClick={load}>{t('refresh')}</button>
      </div>
      <Errors errors={errors} />
      <div className="admin-tabs" role="tablist" aria-label={t('adminCategories')}>
        <button id="store-requests-tab" role="tab" aria-selected={category === 'stores'}
          aria-controls="store-requests-panel" onClick={() => setCategory('stores')}>
          {t('storeRequests')} <span className="admin-tab-count">{items === null ? '…' : storeRequests.length}</span>
        </button>
        <button id="delivery-requests-tab" role="tab" aria-selected={category === 'delivery'}
          aria-controls="delivery-requests-panel" onClick={() => setCategory('delivery')}>
          {t('deliveryRequests')} <span className="admin-tab-count">{items === null ? '…' : deliveryRequests.length}</span>
        </button>
        <button id="accounts-tab" role="tab" aria-selected={category === 'accounts'}
          aria-controls="accounts-panel" onClick={() => setCategory('accounts')}>
          {t('accounts')} <span className="admin-tab-count">{accounts === null ? '…' : accounts.length}</span>
        </button>
        <button id="complaints-tab" role="tab" aria-selected={category === 'complaints'}
          aria-controls="complaints-panel" onClick={() => setCategory('complaints')}>
          {t('complaints')} <span className="admin-tab-count">{complaints === null ? '…' : complaints.length}</span>
        </button>
      </div>
      {category === 'stores' && <section id="store-requests-panel" className="admin-tab-panel" role="tabpanel" aria-labelledby="store-requests-tab">
        {items === null && <p>{t('loading')}</p>}
        {items !== null && storeRequests.length === 0 && <p>{t('noStoreRequests')}</p>}
        {storeRequests.map(item => <Card key={item.id} item={item} config={config} onDone={load} />)}
      </section>}
      {category === 'delivery' && <section id="delivery-requests-panel" className="admin-tab-panel" role="tabpanel" aria-labelledby="delivery-requests-tab">
        {items === null && <p>{t('loading')}</p>}
        {items !== null && deliveryRequests.length === 0 && <p>{t('noDeliveryRequests')}</p>}
        {deliveryRequests.map(item => <Card key={item.id} item={item} config={config} onDone={load} />)}
      </section>}
      {category === 'accounts' && <section id="accounts-panel" className="admin-tab-panel" role="tabpanel" aria-labelledby="accounts-tab">
        {accounts === null && <p>{t('loading')}</p>}
        {accounts?.map(account => (
          <article className="card" key={account.id}>
            <h2>{account.name}</h2>
            <dl>
              <dt>{t('email')}</dt><dd><bdi>{account.email}</bdi></dd>
              <dt>{t('accountType')}</dt><dd>{t(account.role)}</dd>
              <dt>{t('status')}</dt><dd>{account.isSuspended ? t('suspended') : t('active')}</dd>
              {account.suspensionReason && <><dt>{t('suspensionReason')}</dt><dd>{account.suspensionReason}</dd></>}
            </dl>
            {account.documents.map(document => <p key={document.id}>
              {document.fileName} · {document.expiresAt ? new Date(document.expiresAt).toLocaleDateString() : t('noExpiry')}
            </p>)}
            {account.isSuspended
              ? <button className="small" onClick={() => void reactivateAccount(account)}>{t('reactivate')}</button>
              : <button className="small secondary" onClick={() => void suspendAccount(account)}>{t('suspend')}</button>}
          </article>
        ))}
      </section>}
      {category === 'complaints' && <section id="complaints-panel" className="admin-tab-panel" role="tabpanel" aria-labelledby="complaints-tab">
        {complaints === null && <p>{t('loading')}</p>}
        {complaints?.length === 0 && <p>{t('noComplaints')}</p>}
        {complaints?.map(complaint => <ComplaintCard key={complaint.id} item={complaint} />)}
      </section>}
    </section>
  )
}
