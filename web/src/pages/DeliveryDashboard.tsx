import { useEffect, useRef, useState } from 'react'
import { api, toErrors, type FieldError, type MarketplaceOrder } from '../api'
import { useI18n, type Key } from '../i18n'
import { Errors } from '../ui'
import { OrderChat } from './CustomerPortal'

interface OpenOrder {
  id: string; status: string; storeName: string; area: string; createdAt: string; total: number
  items: { productName: string; quantity: number }[]
}
interface DeliveryDashboardData {
  completedDeliveries: number; rating: number; workingArea: string | null; canDeliverNationwide: boolean
  reviews: { rating: number; comment: string; createdAt: string }[]
}

export default function DeliveryDashboard() {
  const { t } = useI18n()
  const [dashboard, setDashboard] = useState<DeliveryDashboardData | null>(null)
  const [openOrders, setOpenOrders] = useState<OpenOrder[]>([])
  const [orders, setOrders] = useState<MarketplaceOrder[]>([])
  const [errors, setErrors] = useState<FieldError[]>([])

  async function refresh() {
    try {
      const [summary, open, current] = await Promise.all([
        api<DeliveryDashboardData>('/delivery/dashboard'),
        api<OpenOrder[]>('/delivery/open-orders'),
        api<MarketplaceOrder[]>('/delivery/orders'),
      ])
      setDashboard(summary); setOpenOrders(open); setOrders(current); setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  useEffect(() => { void refresh() }, [])

  async function claim(id: string) {
    try {
      await api(`/delivery/orders/${id}/claim`, {})
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function markDelivered(id: string) {
    try {
      await api(`/delivery/orders/${id}/delivered`, {})
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function setStatus(id: string, status: 'InTransit' | 'Arrived' | 'DeliveryFailed' | 'ReturnedToStore') {
    try {
      const note = status === 'DeliveryFailed' || status === 'ReturnedToStore'
        ? window.prompt(t(status === 'DeliveryFailed' ? 'deliveryFailedReason' : 'returnReason')) ?? undefined
        : undefined
      await api(`/delivery/orders/${id}/status`, { status, note })
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  return (
    <section className="delivery-dashboard">
      <div className="customer-page-heading"><div><p className="eyebrow">{t('deliveryDashboard')}</p><h1>{t('deliveryHome')}</h1></div>
        <button className="secondary small" onClick={() => void refresh()}>{t('refresh')}</button>
      </div>
      <Errors errors={errors} />
      {dashboard && <div className="delivery-stats">
        <article className="settings-card"><strong>{dashboard.completedDeliveries}</strong><span>{t('ordersDelivered')}</span></article>
        <article className="settings-card"><strong>★ {dashboard.rating.toFixed(1)}</strong><span>{t('customerRating')}</span></article>
        <article className="settings-card"><strong>{dashboard.canDeliverNationwide ? t('nationwideDelivery') : dashboard.workingArea ?? '—'}</strong><span>{t('deliveryCoverage')}</span></article>
      </div>}
      <section className="settings-card">
        <h2>{t('availableOrders')}</h2>
        {openOrders.length === 0 ? <p>{t('noAvailableOrders')}</p> : openOrders.map(order => (
          <article className="courier-order" key={order.id}>
            <div><h3>{order.storeName}</h3><p>{order.area} · {new Date(order.createdAt).toLocaleString()}</p>
              <ul>{order.items.map(item => <li key={item.productName}>{item.productName} × {item.quantity}</li>)}</ul>
              <p>{t('orderTotal')}: {order.total.toFixed(2)} {t('currency')}</p>
            </div>
            <button onClick={() => void claim(order.id)}>{t('claimOrder')}</button>
          </article>
        ))}
      </section>
      <section className="settings-card">
        <h2>{t('myDeliveries')}</h2>
        {orders.length === 0 ? <p>{t('noAssignedOrders')}</p> : orders.map(order => (
          <article className="courier-order assigned-order" key={order.id}>
            <div><div className="order-heading"><h3>{order.storeName}</h3><span className={`badge ${order.status}`}>{t(order.status as Key)}</span></div>
              <p>{order.destinationAddress} · {order.phoneNumber}{order.additionalPhoneNumber ? ` / ${order.additionalPhoneNumber}` : ''}</p>
              <ul>{order.items.map(item => <li key={item.productId}>{item.productName} × {item.quantity}</li>)}</ul>
              {(order.status === 'PickedUp' || order.status === 'InTransit' || order.status === 'Arrived') && <>
                <DeliveryLocationShare orderId={order.id} />
                {order.status === 'PickedUp' && <button className="small" onClick={() => void setStatus(order.id, 'InTransit')}>{t('inTransitOrder')}</button>}
                {order.status === 'InTransit' && <button className="small" onClick={() => void setStatus(order.id, 'Arrived')}>{t('arrivedOrder')}</button>}
                {(order.status === 'InTransit' || order.status === 'Arrived') && <>
                  <button className="small secondary" onClick={() => void setStatus(order.id, 'DeliveryFailed')}>{t('deliveryFailed')}</button>
                  <button className="small secondary" onClick={() => void setStatus(order.id, 'ReturnedToStore')}>{t('returnedToStore')}</button>
                </>}
                <button className="small" onClick={() => void markDelivered(order.id)}>{t('markDelivered')}</button>
                <OrderChat orderId={order.id} />
              </>}
            </div>
          </article>
        ))}
      </section>
      <section className="settings-card">
        <h2>{t('customerReviews')}</h2>
        {dashboard?.reviews.length ? dashboard.reviews.map((review, index) => (
          <blockquote key={`${review.createdAt}-${index}`} className="delivery-review">
            <strong>{'★'.repeat(review.rating)}</strong><p>{review.comment || t('noWrittenReview')}</p>
          </blockquote>
        )) : <p>{t('noReviewsYet')}</p>}
      </section>
    </section>
  )
}

function DeliveryLocationShare({ orderId }: { orderId: string }) {
  const { t } = useI18n()
  const [sharing, setSharing] = useState(false)
  const [errors, setErrors] = useState<FieldError[]>([])
  const lastSentAt = useRef(0)

  useEffect(() => {
    if (!sharing) return
    if (!navigator.geolocation) {
      setErrors([{ field: '', code: 'location_unavailable' }])
      setSharing(false)
      return
    }

    const watchId = navigator.geolocation.watchPosition(position => {
      const now = Date.now()
      if (now - lastSentAt.current < 15000) return
      lastSentAt.current = now
      api(`/delivery/orders/${orderId}/location`, {
        latitude: position.coords.latitude, longitude: position.coords.longitude,
      }, 'PUT').catch(error => setErrors(toErrors(error)))
    }, () => {
      setErrors([{ field: '', code: 'location_denied' }])
      setSharing(false)
    }, { enableHighAccuracy: true, maximumAge: 10000, timeout: 15000 })

    return () => navigator.geolocation.clearWatch(watchId)
  }, [orderId, sharing])

  return <div className="location-sharing">
    <button className="secondary small" onClick={() => { setErrors([]); setSharing(current => !current) }}>
      {sharing ? t('stopLocationSharing') : t('startLocationSharing')}
    </button>
    <Errors errors={errors} />
  </div>
}
