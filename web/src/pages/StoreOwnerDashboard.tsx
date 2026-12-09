import { useEffect, useState, type FormEvent } from 'react'
import { api, toErrors, type DemoProduct, type FieldError, type ProductInput } from '../api'
import { useI18n } from '../i18n'
import { Errors } from '../ui'

interface StoreOrder {
  id: string; status: string; destinationArea: string; createdAt: string; total: number
  items: { productName: string; quantity: number; unitPrice: number }[]
}

const emptyProduct: ProductInput = {
  name: '', nameAr: '', category: '', categoryAr: '', description: '', descriptionAr: '',
  price: 0, quantity: 0, lowStockThreshold: 5,
}

export default function StoreOwnerDashboard() {
  const { t } = useI18n()
  const [products, setProducts] = useState<DemoProduct[]>([])
  const [orders, setOrders] = useState<StoreOrder[]>([])
  const [form, setForm] = useState<ProductInput>(emptyProduct)
  const [stockEdits, setStockEdits] = useState<Record<string, number>>({})
  const [errors, setErrors] = useState<FieldError[]>([])
  const [busy, setBusy] = useState(false)

  async function refresh() {
    try {
      const [items, storeOrders] = await Promise.all([
        api<DemoProduct[]>('/store/products'),
        api<StoreOrder[]>('/store/orders'),
      ])
      setProducts(items)
      setOrders(storeOrders)
      setStockEdits(Object.fromEntries(items.map(item => [item.id, item.quantity])))
      setErrors([])
    } catch (error) { setErrors(toErrors(error)) }
  }

  useEffect(() => { void refresh() }, [])

  async function addProduct(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true); setErrors([])
    try {
      await api<DemoProduct>('/store/products', form)
      setForm(emptyProduct)
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
    finally { setBusy(false) }
  }

  async function updateStock(product: DemoProduct) {
    const quantity = stockEdits[product.id] ?? product.quantity
    setErrors([])
    try {
      await api<DemoProduct>(`/store/products/${product.id}`, {
        name: product.name, nameAr: product.nameAr, category: product.category, categoryAr: product.categoryAr,
        description: product.description, descriptionAr: product.descriptionAr, price: product.price,
        quantity, lowStockThreshold: product.lowStockThreshold,
      }, 'PUT')
      await refresh()
    } catch (error) { setErrors(toErrors(error)) }
  }

  function change<K extends keyof ProductInput>(key: K, value: ProductInput[K]) {
    setForm(current => ({ ...current, [key]: value }))
  }

  return (
    <section className="store-dashboard">
      <div className="customer-page-heading"><div><p className="eyebrow">{t('storeDashboard')}</p><h1>{t('manageShop')}</h1></div>
        <button className="secondary small" onClick={() => void refresh()}>{t('refresh')}</button>
      </div>
      <Errors errors={errors} />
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
            </article>
          ))}
        </div>
      </section>
      <details className="settings-card add-product">
        <summary><span className="add-item-icon" aria-hidden="true">＋</span>{t('addItem')}</summary>
        <form onSubmit={addProduct} className="product-form">
          <label>{t('productName')}<input required maxLength={200} value={form.name} onChange={event => change('name', event.target.value)} /><Errors errors={errors} field="name" /></label>
          <label>{t('productNameAr')}<input maxLength={200} dir="rtl" value={form.nameAr} onChange={event => change('nameAr', event.target.value)} /><Errors errors={errors} field="nameAr" /></label>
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
          <button disabled={busy}>{busy ? t('working') : t('addItem')}</button>
        </form>
      </details>
      <section className="settings-card">
        <h2>{t('storeOrders')}</h2>
        {orders.length === 0 ? <p>{t('noStoreOrders')}</p> : orders.map(order => (
          <article className="store-order" key={order.id}>
            <strong>{order.status}</strong> · {order.destinationArea} · {new Date(order.createdAt).toLocaleString()}
            <ul>{order.items.map(item => <li key={item.productName}>{item.productName} × {item.quantity}</li>)}</ul>
            <strong>{order.total.toFixed(2)} {t('currency')}</strong>
          </article>
        ))}
      </section>
    </section>
  )
}
