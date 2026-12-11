import { useEffect, useState, type FormEvent } from 'react'
import { api, toErrors, type Config, type DemoProduct, type FieldError, type ProductInput } from '../api'
import { useI18n, type Key } from '../i18n'
import { Errors } from '../ui'

interface StoreOrder {
  id: string; status: string; destinationArea: string; createdAt: string; total: number
  items: { productId: string; productName: string; quantity: number; unitPrice: number }[]
}

interface DeliverySettings {
  defaultDeliveryFee: number
  defaultDeliveryTimeMinutes: number
  areaFees: { areaCode: string; fee: number; estimatedDeliveryMinutes: number }[]
}

interface StoreAlert {
  id: string; type: string; orderId: string | null; message: string; isRead: boolean; createdAt: string
}

const emptyProduct: ProductInput = {
  name: '', nameAr: '', brand: '', category: '', categoryAr: '', description: '', descriptionAr: '',
  price: 0, quantity: 0, lowStockThreshold: 5, expiryDate: '',
}

export default function StoreOwnerDashboard({ config }: { config: Config }) {
  const { t, lang } = useI18n()
  const [products, setProducts] = useState<DemoProduct[]>([])
  const [orders, setOrders] = useState<StoreOrder[]>([])
  const [form, setForm] = useState<ProductInput>(emptyProduct)
  const [newImages, setNewImages] = useState<File[]>([])
  const [imageEdits, setImageEdits] = useState<Record<string, File[]>>({})
  const [imageErrors, setImageErrors] = useState<Record<string, FieldError[]>>({})
  const [stockEdits, setStockEdits] = useState<Record<string, number>>({})
  const [errors, setErrors] = useState<FieldError[]>([])
  const [busy, setBusy] = useState(false)
  const [uploadingImagesFor, setUploadingImagesFor] = useState<string | null>(null)
  const [deliverySettings, setDeliverySettings] = useState<DeliverySettings | null>(null)
  const [areaFees, setAreaFees] = useState<Record<string, { fee: number; minutes: number }>>({})
  const [alerts, setAlerts] = useState<StoreAlert[]>([])
  const [alternativeIds, setAlternativeIds] = useState<Record<string, string>>({})

  async function refresh() {
    try {
      const [items, storeOrders, settings, storeAlerts] = await Promise.all([
        api<DemoProduct[]>('/store/products'),
        api<StoreOrder[]>('/store/orders'),
        api<DeliverySettings>('/store/delivery-settings'),
        api<StoreAlert[]>('/store/alerts'),
      ])
      setProducts(items)
      setOrders(storeOrders)
      setDeliverySettings(settings)
      setAlerts(storeAlerts)
      setAreaFees(Object.fromEntries(settings.areaFees.map(item => [item.areaCode, { fee: item.fee, minutes: item.estimatedDeliveryMinutes }])))
      setStockEdits(Object.fromEntries(items.map(item => [item.id, item.quantity])))
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  useEffect(() => { void refresh() }, [])

  async function addProduct(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const formElement = event.currentTarget
    setBusy(true); setErrors([])
    try {
      const body = new FormData()
      Object.entries(form).forEach(([key, value]) => body.append(key, String(value)))
      newImages.forEach(image => body.append('images', image))
      await api<DemoProduct>('/store/products/with-images', body)
      setForm(emptyProduct)
      setNewImages([])
      formElement.reset()
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
    finally { setBusy(false) }
  }

  async function addProductImages(product: DemoProduct) {
    const images = imageEdits[product.id] ?? []
    if (images.length === 0) return
    setUploadingImagesFor(product.id)
    setImageErrors(current => ({ ...current, [product.id]: [] }))
    try {
      const body = new FormData()
      images.forEach(image => body.append('images', image))
      await api<DemoProduct>(`/store/products/${product.id}/images`, body)
      setImageEdits(current => {
        const next = { ...current }
        delete next[product.id]
        return next
      })
      await refresh()
    } catch (error) { setImageErrors(current => ({ ...current, [product.id]: toErrors(error) })) }
    finally { setUploadingImagesFor(null) }
  }

  async function updateStock(product: DemoProduct) {
    const quantity = stockEdits[product.id] ?? product.quantity
    setErrors([])
    try {
      await api<DemoProduct>(`/store/products/${product.id}`, {
        name: product.name, nameAr: product.nameAr, brand: product.brand, category: product.category, categoryAr: product.categoryAr,
        description: product.description, descriptionAr: product.descriptionAr, price: product.price,
        quantity, lowStockThreshold: product.lowStockThreshold, expiryDate: product.expiryDate ?? null,
      }, 'PUT')
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  function change<K extends keyof ProductInput>(key: K, value: ProductInput[K]) {
    setForm(current => ({ ...current, [key]: value }))
  }

  async function saveDeliverySettings(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!deliverySettings) return
    setErrors([])
    try {
      await api('/store/delivery-settings', {
        defaultFee: deliverySettings.defaultDeliveryFee,
        defaultEstimatedDeliveryMinutes: deliverySettings.defaultDeliveryTimeMinutes,
        areaFees: config.areas.map(area => ({
          areaCode: area.code,
          fee: areaFees[area.code]?.fee ?? deliverySettings.defaultDeliveryFee,
          estimatedDeliveryMinutes: areaFees[area.code]?.minutes ?? deliverySettings.defaultDeliveryTimeMinutes,
        })),
      }, 'PUT')
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function setOrderStatus(id: string, status: 'Preparing' | 'ReadyForPickup') {
    setErrors([])
    try {
      await api(`/store/orders/${id}/status`, { status })
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function markAlertRead(id: string) {
    try {
      await api(`/store/alerts/${id}/read`, {})
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  async function proposeAlternative(orderId: string, unavailableProductId: string) {
    const alternativeProductId = alternativeIds[`${orderId}:${unavailableProductId}`]?.trim()
    if (!alternativeProductId) return
    try {
      await api(`/store/orders/${orderId}/alternative`, { unavailableProductId, alternativeProductId })
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  return (
    <section className="store-dashboard">
      <div className="customer-page-heading"><div><p className="eyebrow">{t('storeDashboard')}</p><h1>{t('manageShop')}</h1></div>
        <button className="secondary small" onClick={() => void refresh()}>{t('refresh')}</button>
      </div>
      <Errors errors={errors} />
      <section className="settings-card">
        <h2>{t('storeAlerts')}</h2>
        {alerts.length === 0 ? <p>{t('noStoreAlerts')}</p> : alerts.map(alert => (
          <article className="store-order" key={alert.id}>
            <strong>{t(alert.type === 'NewOrder' ? 'newOrderAlert' : alert.type === 'AlternativeAccepted' ? 'alternativeAccepted' : 'alternativeDeclined')}</strong>
            <p>{alert.message}</p>
            {!alert.isRead && <button className="small secondary" onClick={() => void markAlertRead(alert.id)}>{t('markRead')}</button>}
          </article>
        ))}
      </section>
      <section className="settings-card">
        <h2>{t('inventory')}</h2>
        {products.length === 0 && <p>{t('noProducts')}</p>}
        <div className="inventory-list">
          {products.map(product => (
            <article className={`inventory-item ${product.quantity <= product.lowStockThreshold ? 'low-stock' : ''}`} key={product.id}>
              <div><h3>{product.name}</h3><p>{product.category} · {product.price.toFixed(2)} {t('currency')}</p>
                {product.quantity <= product.lowStockThreshold && <strong className="stock-warning">{t('lowStockAlert', { count: product.quantity })}</strong>}
              </div>
              <label>{t('quantity')}
                <input type="number" min="0" max="1000000" value={stockEdits[product.id] ?? product.quantity}
                  onChange={event => setStockEdits(current => ({ ...current, [product.id]: Number(event.target.value) }))} />
              </label>
              <Errors errors={errors} field="quantity" />
              <button className="small secondary" onClick={() => void updateStock(product)}>{t('saveStock')}</button>
              <div className="inventory-image-tools">
                {product.images.length > 0 && <div className="product-image-gallery">
                  {product.images.map((image, index) => <img key={image.id} src={image.url}
                    alt={`${product.name} ${index + 1}`} loading="lazy" />)}
                </div>}
                <label>{t('addProductPhotos')}
                  <input type="file" accept="image/jpeg,image/png,image/webp" multiple
                    onChange={event => {
                      const files = Array.from(event.currentTarget.files ?? [])
                      setImageEdits(current => ({ ...current, [product.id]: files }))
                      event.currentTarget.value = ''
                    }} />
                  <span className="muted-note">{t('productPhotosHint')}</span>
                </label>
                <button className="small secondary"
                  disabled={uploadingImagesFor === product.id || (imageEdits[product.id]?.length ?? 0) === 0}
                  onClick={() => void addProductImages(product)}>
                  {uploadingImagesFor === product.id ? t('working') : t('addPhotos')}
                </button>
                <Errors errors={imageErrors[product.id] ?? []} field="images" />
              </div>
            </article>
          ))}
        </div>
      </section>
      {deliverySettings && <section className="settings-card">
        <h2>{t('deliveryFees')}</h2>
        <form onSubmit={saveDeliverySettings} className="product-form">
          <label>{t('defaultDeliveryFee')}
            <input type="number" min="0" max="100000" step="0.01"
              value={deliverySettings.defaultDeliveryFee}
              onChange={event => setDeliverySettings(current => current ? { ...current, defaultDeliveryFee: Number(event.target.value) } : current)} />
          </label>
          <label>{t('defaultDeliveryTime')}
            <input type="number" min="1" max="10080"
              value={deliverySettings.defaultDeliveryTimeMinutes}
              onChange={event => setDeliverySettings(current => current ? { ...current, defaultDeliveryTimeMinutes: Number(event.target.value) } : current)} />
          </label>
          {config.areas.map(area => (
            <div className="field" key={area.code}>
              <strong>{area[lang]}</strong>
              <label>{t('deliveryFee')}
                <input type="number" min="0" max="100000" step="0.01"
                  value={areaFees[area.code]?.fee ?? deliverySettings.defaultDeliveryFee}
                  onChange={event => setAreaFees(current => ({ ...current, [area.code]: { fee: Number(event.target.value), minutes: current[area.code]?.minutes ?? deliverySettings.defaultDeliveryTimeMinutes } }))} />
              </label>
              <label>{t('estimatedDeliveryTime')}
                <input type="number" min="1" max="10080"
                  value={areaFees[area.code]?.minutes ?? deliverySettings.defaultDeliveryTimeMinutes}
                  onChange={event => setAreaFees(current => ({ ...current, [area.code]: { fee: current[area.code]?.fee ?? deliverySettings.defaultDeliveryFee, minutes: Number(event.target.value) } }))} />
              </label>
            </div>
          ))}
          <button>{t('saveDeliverySettings')}</button>
        </form>
      </section>}
      <details className="settings-card add-product">
        <summary><span className="add-item-icon" aria-hidden="true">＋</span>{t('addItem')}</summary>
        <form onSubmit={addProduct} className="product-form">
          <label>{t('productName')}<input required maxLength={200} value={form.name} onChange={event => change('name', event.target.value)} /><Errors errors={errors} field="name" /></label>
          <label>{t('productNameAr')}<input maxLength={200} dir="rtl" value={form.nameAr} onChange={event => change('nameAr', event.target.value)} /><Errors errors={errors} field="nameAr" /></label>
          <label>{t('brand')}<input maxLength={100} value={form.brand} onChange={event => change('brand', event.target.value)} /><Errors errors={errors} field="brand" /></label>
          <label>{t('category')}<input required maxLength={100} value={form.category} onChange={event => change('category', event.target.value)} /><Errors errors={errors} field="category" /></label>
          <label>{t('categoryAr')}<input maxLength={100} dir="rtl" value={form.categoryAr} onChange={event => change('categoryAr', event.target.value)} /><Errors errors={errors} field="categoryAr" /></label>
          <label>{t('description')}<textarea required maxLength={2000} value={form.description} onChange={event => change('description', event.target.value)} /><Errors errors={errors} field="description" /></label>
          <label>{t('descriptionAr')}<textarea maxLength={2000} dir="rtl" value={form.descriptionAr} onChange={event => change('descriptionAr', event.target.value)} /><Errors errors={errors} field="descriptionAr" /></label>
          <label>{t('price')}<input required type="number" min="0.01" max="1000000" step="0.01" value={form.price || ''}
            onChange={event => change('price', Number(event.target.value))} /><Errors errors={errors} field="price" /></label>
          <label>{t('quantity')}<input required type="number" min="0" max="1000000" value={form.quantity}
            onChange={event => change('quantity', Number(event.target.value))} /><Errors errors={errors} field="quantity" /></label>
          <label>{t('lowStockThreshold')}<input required type="number" min="0" max="1000000" value={form.lowStockThreshold}
            onChange={event => change('lowStockThreshold', Number(event.target.value))} /><Errors errors={errors} field="lowStockThreshold" /></label>
          <label>{t('expiryDate')}<input type="date" value={form.expiryDate}
            onChange={event => change('expiryDate', event.target.value)} /><Errors errors={errors} field="expiryDate" /></label>
          <label>{t('productPhotos')}
            <input type="file" accept="image/jpeg,image/png,image/webp" multiple
              onChange={event => {
                setNewImages(Array.from(event.target.files ?? []))
                event.currentTarget.value = ''
              }} />
            <span className="muted-note">{t('productPhotosHint')}</span>
            <Errors errors={errors} field="images" />
          </label>
          <button disabled={busy}>{busy ? t('working') : t('addItem')}</button>
        </form>
      </details>
      <section className="settings-card">
        <h2>{t('storeOrders')}</h2>
        {orders.length === 0 ? <p>{t('noStoreOrders')}</p> : orders.map(order => (
          <article className="store-order" key={order.id}>
            <strong>{t(order.status as Key)}</strong> · {order.destinationArea} · {new Date(order.createdAt).toLocaleString()}
            <ul>{order.items.map(item => <li key={item.productId}>
              {item.productName} × {item.quantity}
              <label>{t('alternativeProductId')}
                <input value={alternativeIds[`${order.id}:${item.productId}`] ?? ''}
                  onChange={event => setAlternativeIds(current => ({ ...current, [`${order.id}:${item.productId}`]: event.target.value }))} />
              </label>
              <button className="small secondary" onClick={() => void proposeAlternative(order.id, item.productId)}>{t('proposeAlternative')}</button>
            </li>)}</ul>
            <strong>{order.total.toFixed(2)} {t('currency')}</strong>
            {order.status === 'Confirmed' && <button className="small" onClick={() => void setOrderStatus(order.id, 'Preparing')}>{t('preparingOrder')}</button>}
            {order.status === 'Preparing' && <button className="small" onClick={() => void setOrderStatus(order.id, 'ReadyForPickup')}>{t('readyForPickup')}</button>}
          </article>
        ))}
      </section>
    </section>
  )
}
