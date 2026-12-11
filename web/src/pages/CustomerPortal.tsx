import { createContext, useEffect, useState, useContext, type FormEvent } from 'react'
import { Link, NavLink, Outlet, useNavigate } from 'react-router-dom'
import { api, toErrors, type ChatMessage, type Config, type DeliveryFeeQuote, type DemoCatalogData, type DemoProduct, type DemoStore, type FieldError, type MarketplaceOrder, type Me } from '../api'
import { useI18n, type Key } from '../i18n'
import { Errors } from '../ui'

export interface CartLine {
  key: string
  storeSlug: string
  storeName: string
  product: DemoProduct
  quantity: number
}

export interface CustomerPortalContext {
  catalog: DemoCatalogData | null
  cart: CartLine[]
  addToCart: (store: DemoStore, product: DemoProduct) => void
  setQuantity: (key: string, quantity: number) => void
  removeFromCart: (key: string) => void
  clearCart: () => void
  config: Config
}

const PortalContext = createContext<CustomerPortalContext | null>(null)

export function useCustomerPortal() {
  const context = useContext(PortalContext)
  if (!context) throw new Error('Customer portal context is unavailable.')
  return context
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}

function isCartLine(value: unknown): value is CartLine {
  if (!isRecord(value) || !isRecord(value.product)) return false
  const product = value.product
  return typeof value.key === 'string'
    && typeof value.storeSlug === 'string'
    && typeof value.storeName === 'string'
    && typeof value.quantity === 'number' && Number.isInteger(value.quantity) && value.quantity > 0
    && typeof product.name === 'string'
    && typeof product.nameAr === 'string'
    && typeof product.category === 'string'
    && typeof product.categoryAr === 'string'
    && typeof product.description === 'string'
    && typeof product.descriptionAr === 'string'
    && typeof product.id === 'string'
    && typeof product.storeOwnerId === 'string'
    && typeof product.quantity === 'number'
    && typeof product.lowStockThreshold === 'number'
    && typeof product.isAvailable === 'boolean'
    && typeof product.price === 'number' && Number.isFinite(product.price) && product.price >= 0
}

function savedCart(storageKey: string): CartLine[] {
  try {
    const saved: unknown = JSON.parse(localStorage.getItem(storageKey) ?? '[]')
    return Array.isArray(saved) ? saved.filter(isCartLine) : []
  } catch {
    return []
  }
}

export function CustomerPortal({ me, config }: { me: Me; config: Config }) {
  const { t } = useI18n()
  const cartStorageKey = `glowcare-cart:${me.id}`
  const [catalog, setCatalog] = useState<DemoCatalogData | null>(null)
  const [cart, setCart] = useState<CartLine[]>(() => savedCart(cartStorageKey))
  const [errors, setErrors] = useState<FieldError[]>([])

  useEffect(() => {
    api<DemoCatalogData>('/catalog').then(setCatalog).catch(e => setErrors(toErrors(e)))
  }, [])

  useEffect(() => {
    try { localStorage.setItem(cartStorageKey, JSON.stringify(cart)) } catch { /* Cart remains available for this visit. */ }
  }, [cart, cartStorageKey])

  function addToCart(store: DemoStore, product: DemoProduct) {
    const key = `${store.slug}:${product.name}`
    setCart(current => {
      const existing = current.find(line => line.key === key)
      if (existing && existing.quantity >= product.quantity) return current
      return existing
        ? current.map(line => line.key === key ? { ...line, quantity: line.quantity + 1 } : line)
        : [...current, { key, storeSlug: store.slug, storeName: store.name, product, quantity: 1 }]
    })
  }

  function setQuantity(key: string, quantity: number) {
    setCart(current => {
      if (!Number.isFinite(quantity) || quantity < 1) return current.filter(line => line.key !== key)
      const line = current.find(item => item.key === key)
      if (line && line.product.quantity === 0) return current.filter(item => item.key !== key)
      return current.map(line => line.key === key
        ? { ...line, quantity: Math.min(Math.floor(quantity), line.product.quantity) }
        : line)
    })
  }

  function removeFromCart(key: string) {
    setCart(current => current.filter(line => line.key !== key))
  }

  function clearCart() {
    setCart([])
  }

  const portal: CustomerPortalContext = { catalog, cart, addToCart, setQuantity, removeFromCart, clearCart, config }
  const cartCount = cart.reduce((total, line) => total + line.quantity, 0)

  return (
    <PortalContext.Provider value={portal}>
      <div className="customer-layout">
        <aside className="customer-sidebar" aria-label={t('customerNavigation')}>
          <div className="sidebar-account">
            <span className="sidebar-avatar">{me.name.slice(0, 1).toUpperCase()}</span>
            <div><strong>{me.name}</strong><small>{t('Customer')}</small></div>
          </div>
          <nav className="sidebar-nav">
            <NavLink to="/shop">{t('shop')}</NavLink>
            <NavLink to="/cart">{t('cart')}<span className="cart-count">{cartCount}</span></NavLink>
            <NavLink to="/complaints">{t('complaints')}</NavLink>
            <NavLink to="/settings">{t('settings')}</NavLink>
          </nav>
          <p className="sidebar-demo-note">{t('demoCatalogLabel')}</p>
        </aside>
        <section className="customer-content">
          <Errors errors={errors} />
          {catalog ? <Outlet context={portal} /> : errors.length === 0 && <p>{t('loading')}</p>}
        </section>
      </div>
    </PortalContext.Provider>
  )
}

export function CustomerCart() {
  const { t, lang } = useI18n()
  const { cart, setQuantity, removeFromCart, clearCart, config } = useCustomerPortal()
  const navigate = useNavigate()
  const [address, setAddress] = useState('')
  const [area, setArea] = useState('')
  const [phone, setPhone] = useState('')
  const [additionalPhone, setAdditionalPhone] = useState('')
  const [coordinates, setCoordinates] = useState<{ latitude: number; longitude: number } | null>(null)
  const [errors, setErrors] = useState<FieldError[]>([])
  const [busy, setBusy] = useState(false)
  const [deliveryQuotes, setDeliveryQuotes] = useState<DeliveryFeeQuote[]>([])
  const total = cart.reduce((sum, line) => sum + line.product.price * line.quantity, 0)
  const deliveryFee = deliveryQuotes.reduce((sum, quote) => sum + quote.fee, 0)
  const estimatedDeliveryMinutes = deliveryQuotes.length === 0 ? 0 : Math.max(...deliveryQuotes.map(quote => quote.estimatedDeliveryMinutes))

  useEffect(() => {
    if (!area || cart.length === 0) {
      setDeliveryQuotes([])
      return
    }
    const storeIds = [...new Set(cart.map(line => line.product.storeOwnerId))].join(',')
    api<DeliveryFeeQuote[]>(`/delivery-fees?area=${encodeURIComponent(area)}&storeIds=${encodeURIComponent(storeIds)}`)
      .then(setDeliveryQuotes)
      .catch(error => setErrors(toErrors(error)))
  }, [area, cart])

  async function checkout(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setErrors([])
    try {
      await api('/orders/checkout', {
        destinationAddress: address,
        destinationArea: area,
        phoneNumber: phone,
        additionalPhoneNumber: additionalPhone,
        destinationLatitude: coordinates?.latitude ?? null,
        destinationLongitude: coordinates?.longitude ?? null,
        items: cart.map(line => ({ productId: line.product.id, quantity: line.quantity })),
      })
      clearCart()
      navigate('/orders')
    } catch (e) { setErrors(toErrors(e)) }
    finally { setBusy(false) }
  }

  function shareDestination() {
    if (!navigator.geolocation) return setErrors([{ field: '', code: 'location_unavailable' }])
    navigator.geolocation.getCurrentPosition(
      position => setCoordinates({ latitude: position.coords.latitude, longitude: position.coords.longitude }),
      () => setErrors([{ field: '', code: 'location_denied' }]),
      { enableHighAccuracy: true, timeout: 10000 },
    )
  }

  return (
    <section>
      <div className="customer-page-heading"><h1>{t('cart')}</h1></div>
      {cart.length === 0 ? <div className="empty-state"><p>{t('emptyCart')}</p><Link className="button" to="/shop">{t('continueShopping')}</Link></div> : <>
        <div className="cart-list">
          {cart.map(line => (
            <article className="cart-item" key={line.key}>
              <div className="cart-product">
                <Link to={`/shop/stores/${line.storeSlug}`}>{line.storeName}</Link>
                <h2>{lang === 'ar' ? line.product.nameAr : line.product.name}</h2>
                <span>{(line.product.price * line.quantity).toFixed(2)} {t('currency')}</span>
              </div>
              <div className="cart-controls">
                <label htmlFor={`quantity-${line.key}`}>{t('quantity')}</label>
                <input id={`quantity-${line.key}`} type="number" min="1" value={line.quantity}
                  onChange={event => setQuantity(line.key, Number(event.target.value))} />
                <button className="link" onClick={() => removeFromCart(line.key)}>{t('remove')}</button>
              </div>
            </article>
          ))}
        </div>
        <div className="cart-total"><strong>{t('cartTotal')}</strong><strong>{total.toFixed(2)} {t('currency')}</strong></div>
        <form className="settings-card checkout-form" onSubmit={checkout}>
          <h2>{t('checkout')}</h2>
          <div className="field">
            <label htmlFor="checkout-address">{t('deliveryAddress')}</label>
            <textarea id="checkout-address" autoComplete="street-address" required maxLength={1000}
              value={address} onChange={event => setAddress(event.target.value)} />
            <Errors errors={errors} field="destinationAddress" />
          </div>
          <div className="field">
            <label htmlFor="checkout-area">{t('workingArea')}</label>
            <select id="checkout-area" required value={area} onChange={event => setArea(event.target.value)}>
              <option value="">{t('chooseArea')}</option>
              {config.areas.map(item => <option key={item.code} value={item.code}>{item[lang]}</option>)}
            </select>
            <Errors errors={errors} field="destinationArea" />
          </div>
          {area && deliveryQuotes.length > 0 && <div className="settings-card">
            <p><strong>{t('deliveryFee')}:</strong> {deliveryFee.toFixed(2)} {t('currency')}</p>
            <p><strong>{t('estimatedDeliveryTime')}:</strong> {estimatedDeliveryMinutes} {t('minutes')}</p>
            <p><strong>{t('orderTotal')}:</strong> {(total + deliveryFee).toFixed(2)} {t('currency')}</p>
          </div>}
          <div className="field">
            <label htmlFor="checkout-phone">{t('phoneNumber')}</label>
            <input id="checkout-phone" type="tel" autoComplete="tel" required value={phone}
              onChange={event => setPhone(event.target.value)} />
            <Errors errors={errors} field="phoneNumber" />
          </div>
          <div className="field">
            <label htmlFor="checkout-phone-alt">{t('additionalPhoneNumber')}</label>
            <input id="checkout-phone-alt" type="tel" autoComplete="tel" value={additionalPhone}
              onChange={event => setAdditionalPhone(event.target.value)} />
            <Errors errors={errors} field="additionalPhoneNumber" />
          </div>
          <button type="button" className="secondary" onClick={shareDestination}>{t('shareDeliveryLocation')}</button>
          {coordinates && <p className="success-message">{t('locationSaved')}</p>}
          <p className="muted-note">{t('cashOnDeliveryNote')}</p>
          <Errors errors={errors} />
          <button disabled={busy}>{busy ? t('working') : t('placeOrder')}</button>
          <Errors errors={errors} field="items" />
        </form>
      </>}
    </section>
  )
}

export function OrderChat({ orderId }: { orderId: string }) {
  const { t } = useI18n()
  const [messages, setMessages] = useState<ChatMessage[]>([])
  const [message, setMessage] = useState('')
  const [errors, setErrors] = useState<FieldError[]>([])

  useEffect(() => {
    let active = true
    const refresh = () => api<ChatMessage[]>(`/orders/${orderId}/messages`).then(value => {
      if (active) setMessages(value)
    }).catch(error => { if (active) setErrors(toErrors(error)) })
    void refresh()
    const timer = window.setInterval(refresh, 4000)
    return () => { active = false; window.clearInterval(timer) }
  }, [orderId])

  async function send(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    try {
      await api(`/orders/${orderId}/messages`, { message })
      setMessage('')
      setMessages(await api<ChatMessage[]>(`/orders/${orderId}/messages`))
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  return (
    <details className="order-chat">
      <summary>{t('chatWithCourier')}</summary>
      <div className="chat-messages" aria-live="polite">
        {messages.map(item => <p key={item.id}><b>{new Date(item.createdAt).toLocaleTimeString()}</b> {item.message}</p>)}
      </div>
      <form onSubmit={send}>
        <input aria-label={t('message')} maxLength={2000} value={message} onChange={event => setMessage(event.target.value)} />
        <button className="small">{t('send')}</button>
      </form>
      <Errors errors={errors} />
    </details>
  )
}

function MapPreview({ label, latitude, longitude }: { label: string; latitude: number | null; longitude: number | null }) {
  const { t } = useI18n()
  if (latitude === null || longitude === null) return <p className="muted-note">{t('locationNotShared')}</p>
  const delta = 0.02
  const params = new URLSearchParams({
    bbox: `${longitude - delta},${latitude - delta},${longitude + delta},${latitude + delta}`,
    layer: 'mapnik',
    marker: `${latitude},${longitude}`,
  })
  return <div className="map-panel"><strong>{label}</strong>
    <iframe title={label} loading="lazy" referrerPolicy="no-referrer" src={`https://www.openstreetmap.org/export/embed.html?${params}`} />
  </div>
}

export function CustomerOrders() {
  const { t, lang } = useI18n()
  const [orders, setOrders] = useState<MarketplaceOrder[]>([])
  const [reviewed, setReviewed] = useState<string[]>([])
  const [productReviewed, setProductReviewed] = useState<string[]>([])
  const [storeReviewed, setStoreReviewed] = useState<string[]>([])
  const [cancellationReasons, setCancellationReasons] = useState<Record<string, string>>({})
  const [errors, setErrors] = useState<FieldError[]>([])
  interface AlternativeProposal {
    id: string; unavailableProductName: string | null; alternativeProductName: string | null
    alternativePrice: number | null; status: string
  }
  const [alternatives, setAlternatives] = useState<Record<string, AlternativeProposal[]>>({})

  useEffect(() => {
    let active = true
    const refresh = () => api<MarketplaceOrder[]>('/orders').then(async value => {
      if (!active) return
      setOrders(value)
      const entries = await Promise.all(value.map(async order => [
        order.id,
        await api<AlternativeProposal[]>(`/orders/${order.id}/alternatives`).catch(() => []),
      ] as const))
      if (active) setAlternatives(Object.fromEntries(entries))
    }).catch(error => { if (active) setErrors(toErrors(error)) })
    void refresh()
    const timer = window.setInterval(refresh, 8000)
    return () => { active = false; window.clearInterval(timer) }
  }, [])

  async function review(orderId: string, rating: number) {
    try {
      await api(`/orders/${orderId}/review`, { rating, comment: '' })
      setReviewed(current => current.includes(orderId) ? current : [...current, orderId])
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function productReview(orderId: string, productId: string, rating: number) {
    try {
      await api(`/orders/${orderId}/product-review`, { productId, rating, comment: '' })
      setProductReviewed(current => current.includes(`${orderId}:${productId}`) ? current : [...current, `${orderId}:${productId}`])
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function storeReview(orderId: string, rating: number) {
    try {
      await api(`/orders/${orderId}/store-review`, { rating, comment: '' })
      setStoreReviewed(current => current.includes(orderId) ? current : [...current, orderId])
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function cancelOrder(orderId: string) {
    const reason = cancellationReasons[orderId]?.trim()
    if (!reason) {
      setErrors([{ field: 'reason', code: 'invalid_cancellation_reason' }])
      return
    }
    try {
      await api(`/orders/${orderId}/cancel`, { reason })
      setOrders(current => current.map(order => order.id === orderId
        ? { ...order, status: 'Cancelled', cancellationReason: reason, cancelledAt: new Date().toISOString() }
        : order))
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function confirmReceived(orderId: string) {
    try {
      await api(`/orders/${orderId}/confirm-received`, {})
      setOrders(current => current.map(order => order.id === orderId
        ? { ...order, status: 'Completed', completedAt: new Date().toISOString() }
        : order))
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function respondToAlternative(orderId: string, proposalId: string, action: 'accept' | 'decline') {
    try {
      await api(`/orders/${orderId}/alternatives/${proposalId}/${action}`, {})
      setAlternatives(current => ({
        ...current,
        [orderId]: (current[orderId] ?? []).map(item => item.id === proposalId
          ? { ...item, status: action === 'accept' ? 'Accepted' : 'Declined' }
          : item),
      }))
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  return (
    <section>
      <h1>{t('myOrders')}</h1>
      <Errors errors={errors} />
      {orders.length === 0 && <p className="empty-state">{t('noOrders')}</p>}
      <div className="order-list">
        {orders.map(order => (
          <article className="settings-card order-card" key={order.id}>
            <div className="order-heading"><h2>{order.storeName}</h2><span className={`badge ${order.status}`}>{t(order.status)}</span></div>
            <p>{t('subtotal')}: {order.subtotal.toFixed(2)} {t('currency')} · {t('deliveryFee')}: {order.deliveryFee.toFixed(2)} {t('currency')} · {t('estimatedDeliveryTime')}: {order.estimatedDeliveryTimeMinutes} {t('minutes')}</p>
            <p>{t('orderTotal')}: <strong>{order.total.toFixed(2)} {t('currency')}</strong> · {t('paymentCashOnDelivery')}</p>
            <ul>{order.items.map(item => <li key={item.productId}>{lang === 'ar' ? item.productName : item.productName} × {item.quantity}</li>)}</ul>
            <p>{order.destinationAddress} · {order.phoneNumber}{order.additionalPhoneNumber ? ` / ${order.additionalPhoneNumber}` : ''}</p>
            {(alternatives[order.id] ?? []).filter(item => item.status === 'Proposed').map(item => (
              <div className="settings-card" key={item.id}>
                <strong>{t('alternativeProposal')}</strong>
                <p>{item.unavailableProductName} → {item.alternativeProductName} · {item.alternativePrice?.toFixed(2)} {t('currency')}</p>
                <button className="small" onClick={() => void respondToAlternative(order.id, item.id, 'accept')}>{t('acceptAlternative')}</button>
                <button className="small secondary" onClick={() => void respondToAlternative(order.id, item.id, 'decline')}>{t('declineAlternative')}</button>
              </div>
            ))}
            <div className="order-timeline" aria-label={t('orderTimeline')}>
              {order.timeline.map((event, index) => (
                <div className="timeline-entry" key={`${event.changedAt}-${index}`}>
                  <span className="badge">{t(event.status as Key)}</span>
                  <div><small>{new Date(event.changedAt).toLocaleString(lang === 'ar' ? 'ar-EG' : 'en-GB')}</small><p>{event.note}</p></div>
                </div>
              ))}
            </div>
            <div className="order-maps">
              <MapPreview label={t('courierLocation')} latitude={order.currentLatitude} longitude={order.currentLongitude} />
              <MapPreview label={t('deliveryDestination')} latitude={order.destinationLatitude} longitude={order.destinationLongitude} />
            </div>
            {(order.status === 'Confirmed' || order.status === 'Preparing' || order.status === 'ReadyForPickup') && <div className="field">
              <label htmlFor={`cancel-${order.id}`}>{t('cancellationReason')}</label>
              <input id={`cancel-${order.id}`} maxLength={1000} value={cancellationReasons[order.id] ?? ''}
                onChange={event => setCancellationReasons(current => ({ ...current, [order.id]: event.target.value }))} />
              <button className="small secondary" onClick={() => void cancelOrder(order.id)}>{t('cancelOrder')}</button>
            </div>}
            {(order.status === 'Confirmed' || order.status === 'Preparing' || order.status === 'ReadyForPickup' || order.status === 'PickedUp' || order.status === 'InTransit' || order.status === 'Arrived') && <OrderChat orderId={order.id} />}
            {order.status === 'Delivered' && <button className="small" onClick={() => void confirmReceived(order.id)}>{t('confirmReceived')}</button>}
            {order.status === 'Completed' && !reviewed.includes(order.id) && <div className="rating-picker">
              <span>{t('rateCourier')}</span>
              {[1, 2, 3, 4, 5].map(rating => <button key={rating} className="link" onClick={() => review(order.id, rating)} aria-label={`${rating} stars`}>★</button>)}
            </div>}
            {order.status === 'Completed' && !storeReviewed.includes(order.id) && <div className="rating-picker">
              <span>{t('rateStore')}</span>
              {[1, 2, 3, 4, 5].map(rating => <button key={rating} className="link" onClick={() => storeReview(order.id, rating)} aria-label={`${rating} stars`}>★</button>)}
            </div>}
            {order.status === 'Completed' && <div className="rating-picker">
              {order.items.map(item => !productReviewed.includes(`${order.id}:${item.productId}`) && (
                <div key={item.productId}><span>{t('rateProduct')}: {item.productName}</span>
                  {[1, 2, 3, 4, 5].map(rating => <button key={rating} className="link" onClick={() => productReview(order.id, item.productId, rating)} aria-label={`${rating} stars`}>★</button>)}
                </div>
              ))}
            </div>}
          </article>
        ))}
      </div>
    </section>
  )
}

export function CustomerSettings({ me }: { me: Me }) {
  const { t, lang, toggle } = useI18n()
  return (
    <section className="settings-page">
      <h1>{t('settings')}</h1>
      <article className="settings-card">
        <h2>{t('accountSettings')}</h2>
        <dl><dt>{t('name')}</dt><dd>{me.name}</dd><dt>{t('email')}</dt><dd><bdi>{me.email}</bdi></dd></dl>
      </article>
      <article className="settings-card">
        <h2>{t('languageSettings')}</h2>
        <p>{lang === 'ar' ? t('arabicSelected') : t('englishSelected')}</p>
        <button className="secondary" onClick={toggle}>{t('switchLanguage')}</button>
      </article>
    </section>
  )
}

export function CustomerComplaint() {
  const { t } = useI18n()
  const [type, setType] = useState('order')
  const [orders, setOrders] = useState<MarketplaceOrder[]>([])
  const [orderId, setOrderId] = useState('')
  const [productId, setProductId] = useState('')
  const [subject, setSubject] = useState('')
  const [message, setMessage] = useState('')
  const [errors, setErrors] = useState<FieldError[]>([])
  const [sent, setSent] = useState(false)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    api<MarketplaceOrder[]>('/orders').then(setOrders).catch(error => setErrors(toErrors(error)))
  }, [])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setErrors([]); setSent(false)
    try {
      await api('/complaints', { type, subject, message, orderId: orderId || null, productId: productId || null })
      setSubject(''); setMessage(''); setSent(true)
    } catch (e) { setErrors(toErrors(e)) }
    finally { setBusy(false) }
  }

  return (
    <section className="complaint-page">
      <h1>{t('complaints')}</h1>
      <p className="muted-note">{t('complaintIntro')}</p>
      <form className="settings-card" onSubmit={submit} noValidate>
        <div className="field">
          <label htmlFor="complaint-type">{t('complaintType')}</label>
          <select id="complaint-type" value={type} onChange={event => setType(event.target.value)}>
            <option value="order">{t('complaintOrder')}</option>
            <option value="product">{t('complaintProduct')}</option>
            <option value="store">{t('complaintStore')}</option>
            <option value="delivery">{t('complaintDelivery')}</option>
          </select>
          <Errors errors={errors} field="type" />
        </div>
        <div className="field">
          <label htmlFor="complaint-order">{t('complaintChooseOrder')}</label>
          <select id="complaint-order" required value={orderId} onChange={event => { setOrderId(event.target.value); setProductId('') }}>
            <option value="">{t('chooseOrder')}</option>
            {orders.map(order => <option key={order.id} value={order.id}>{order.storeName} — {order.id.slice(0, 8)}</option>)}
          </select>
          <Errors errors={errors} field="orderId" />
        </div>
        {type === 'product' && <div className="field">
          <label htmlFor="complaint-product">{t('complaintChooseProduct')}</label>
          <select id="complaint-product" required value={productId} onChange={event => setProductId(event.target.value)}>
            <option value="">{t('chooseProduct')}</option>
            {orders.find(order => order.id === orderId)?.items.map(item => <option key={item.productId} value={item.productId}>{item.productName}</option>)}
          </select>
          <Errors errors={errors} field="productId" />
        </div>}
        <div className="field">
          <label htmlFor="complaint-subject">{t('subject')}</label>
          <input id="complaint-subject" maxLength={160} value={subject}
            onChange={event => setSubject(event.target.value)} />
          <Errors errors={errors} field="subject" />
        </div>
        <div className="field">
          <label htmlFor="complaint-message">{t('message')}</label>
          <textarea id="complaint-message" minLength={10} maxLength={5000} rows={6} value={message}
            onChange={event => setMessage(event.target.value)} />
          <Errors errors={errors} field="message" />
        </div>
        <Errors errors={errors} />
        <button disabled={busy}>{busy ? t('working') : t('sendComplaint')}</button>
        {sent && <p className="success-message" role="status">{t('complaintSent')}</p>}
      </form>
    </section>
  )
}
