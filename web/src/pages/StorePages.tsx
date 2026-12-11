import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { type DemoProduct, type DemoStore } from '../api'
import { useI18n, type Key } from '../i18n'
import { useCustomerPortal } from './CustomerPortal'

const categoryKeys: Record<string, Key> = {
  Bodycare: 'categoryBodycare',
  Haircare: 'categoryHaircare',
  Makeup: 'categoryMakeup',
  Perfume: 'categoryPerfume',
  Skincare: 'categorySkincare',
}

function ProductCard({ store, product }: { store: DemoStore; product: DemoProduct }) {
  const { t, lang } = useI18n()
  const { addToCart } = useCustomerPortal()
  return (
    <article className="product-card">
      {product.images.length > 0 && <div className="product-image-gallery">
        {product.images.map((image, index) => <img key={image.id} src={image.url}
          alt={`${lang === 'ar' ? product.nameAr : product.name} ${index + 1}`} loading="lazy" />)}
      </div>}
      <span className="product-category">{lang === 'ar' ? product.categoryAr : product.category}</span>
      <h3>{lang === 'ar' ? product.nameAr : product.name}</h3>
      <p>{lang === 'ar' ? product.descriptionAr : product.description}</p>
      {product.reviewCount > 0 && <Rating rating={product.rating} reviews={product.reviewCount} />}
      {product.reviews?.slice(0, 2).map((review, index) => <blockquote key={`${review.createdAt}-${index}`}><strong>{'★'.repeat(review.rating)}</strong><p>{review.comment || t('noWrittenReview')}</p></blockquote>)}
      {product.quantity <= product.lowStockThreshold && <p className="stock-warning">{t('onlyStockLeft', { count: product.quantity })}</p>}
      <div className="product-buy">
        <strong>{product.price.toFixed(2)} {t('currency')}</strong>
        <button className="small" disabled={!product.isAvailable || product.quantity === 0}
          onClick={() => addToCart(store, product)}>{product.isAvailable ? t('addToCart') : t('soldOut')}</button>
      </div>
    </article>
  )
}

function Rating({ rating, reviews }: { rating: number; reviews: number }) {
  const { t } = useI18n()
  return <span className="rating"><span aria-hidden="true">★</span> {rating.toFixed(1)} <span className="muted-note">({t('reviewCount', { count: reviews })})</span></span>
}

export function StoreDirectory() {
  const { catalog } = useCustomerPortal()
  const { t, lang } = useI18n()
  const [search, setSearch] = useState('')
  const [category, setCategory] = useState('')
  const [minPrice, setMinPrice] = useState('')
  const [maxPrice, setMaxPrice] = useState('')
  const [minRating, setMinRating] = useState('')
  const filteredStores = catalog?.stores
    .filter(store => Number(minRating) <= 0 || store.rating >= Number(minRating))
    .map(store => ({
      ...store,
      products: store.products.filter(product =>
        (!search || `${product.brand} ${product.name} ${product.nameAr}`.toLowerCase().includes(search.toLowerCase()))
        && (!category || product.category === category)
        && (!minPrice || product.price >= Number(minPrice))
        && (!maxPrice || product.price <= Number(maxPrice))),
    }))
    .filter(store => store.products.length > 0) ?? []
  const categories = [...new Set(catalog?.stores.flatMap(store => store.products.map(product => product.category)) ?? [])]
  const comparisons = (catalog?.stores.flatMap(store => store.products.map(product => ({ store, product }))) ?? [])
    .reduce<Array<{ name: string; offers: Array<{ store: DemoStore; product: DemoProduct }> }>>((groups, offer) => {
      const name = (offer.product.brand || offer.product.name).trim()
      const existing = groups.find(group => group.name.toLowerCase() === name.toLowerCase())
      if (existing) existing.offers.push(offer)
      else groups.push({ name, offers: [offer] })
      return groups
    }, [])
    .filter(group => group.offers.length > 1)

  return (
    <section>
      <div className="customer-page-heading">
        <div><p className="eyebrow">{t('demoCatalogLabel')}</p><h1>{t('catalogTitle')}</h1><p>{t('catalogIntro')}</p></div>
      </div>
      <div className="search-filters">
        <input aria-label={t('searchProducts')} placeholder={t('searchProducts')} value={search} onChange={event => setSearch(event.target.value)} />
        <select aria-label={t('category')} value={category} onChange={event => setCategory(event.target.value)}>
          <option value="">{t('allProducts')}</option>
          {categories.map(item => <option key={item} value={item}>{lang === 'ar' ? (catalog?.stores.flatMap(store => store.products).find(product => product.category === item)?.categoryAr ?? item) : item}</option>)}
        </select>
        <input aria-label={t('minPrice')} type="number" min="0" placeholder={t('minPrice')} value={minPrice} onChange={event => setMinPrice(event.target.value)} />
        <input aria-label={t('maxPrice')} type="number" min="0" placeholder={t('maxPrice')} value={maxPrice} onChange={event => setMaxPrice(event.target.value)} />
        <input aria-label={t('minStoreRating')} type="number" min="0" max="5" step="0.1" placeholder={t('minStoreRating')} value={minRating} onChange={event => setMinRating(event.target.value)} />
        <button type="button" className="button secondary" onClick={() => { setSearch(''); setCategory(''); setMinPrice(''); setMaxPrice(''); setMinRating('') }}>{t('clearFilters')}</button>
      </div>
      <div className="store-grid">
        {filteredStores.map(store => (
          <article className="store-card store-tile" key={store.slug}>
            <div className="store-heading">
              <div>
                <h2><Link to={`/shop/stores/${store.slug}`}>{store.name}</Link></h2>
                <p>{lang === 'ar' ? store.descriptionAr : store.description}</p>
              </div>
              <Rating rating={store.rating} reviews={store.reviewCount} />
            </div>
            <p className="store-owner">{t('storeBy')} <Link to={`/shop/stores/${store.slug}/profile`}>{store.owner}</Link></p>
            <div className="actions">
              <Link className="button" to={`/shop/stores/${store.slug}`}>{t('visitStore')}</Link>
              <Link to={`/shop/stores/${store.slug}/profile`}>{t('viewProfile')}</Link>
            </div>
          </article>
        ))}
      </div>
      <section className="comparison-section">
        <div className="customer-page-heading"><div><h2>{t('comparePrices')}</h2></div></div>
        {comparisons.length === 0
          ? <p>{t('noComparison')}</p>
          : comparisons.map(group => (
            <article className="comparison-card" key={group.name}>
              <h3>{group.name}</h3>
              <div className="comparison-grid">
                {group.offers.map(({ store, product }) => (
                  <div key={`${store.storeOwnerId}:${product.id}`}>
                    <strong>{store.name}</strong>
                    <p>{product.price.toFixed(2)} {t('currency')}</p>
                    <p className="muted-note">{t('deliveryFee')}: 0.00 {t('currency')}</p>
                  </div>
                ))}
              </div>
            </article>
          ))}
      </section>
      <section className="delivery-directory">
        <div className="customer-page-heading"><div><h2>{t('deliveryPartners')}</h2><p>{t('deliveryIntro')}</p></div></div>
        <div className="delivery-grid">
          {catalog?.deliveryPersonnel.map(person => (
            <article className="delivery-card" key={person.slug}>
              <h3><Link to={`/shop/delivery/${person.slug}`}>{person.name}</Link></h3>
              <p>{lang === 'ar' ? person.descriptionAr : person.description}</p>
              <span className="rating">★ {person.rating.toFixed(1)} · {t('deliveriesCount', { count: person.completedDeliveries })}</span>
            </article>
          ))}
        </div>
      </section>
    </section>
  )
}

export function Storefront() {
  const { slug = '' } = useParams()
  const { catalog, cart } = useCustomerPortal()
  const { t, lang } = useI18n()
  const [category, setCategory] = useState('')
  const store = catalog?.stores.find(item => item.slug === slug)
  if (!store) return <p>{t('notFound')}</p>
  const categories = [...new Set(store.products.map(product => product.category))]
  const products = category ? store.products.filter(product => product.category === category) : store.products
  const quantityInCart = (product: DemoProduct) => cart.find(line => line.key === `${store.slug}:${product.name}`)?.quantity ?? 0

  return (
    <section>
      <div className="storefront-heading">
        <div>
          <Link to="/shop">{t('backToShop')}</Link>
          <h1>{store.name}</h1>
          <p>{lang === 'ar' ? store.descriptionAr : store.description}</p>
          <Rating rating={store.rating} reviews={store.reviewCount} />
        </div>
        <Link className="button secondary" to={`/shop/stores/${store.slug}/profile`}>{t('viewProfile')}</Link>
      </div>
      <div className="storefront-layout">
        <aside className="category-sidebar" aria-label={t('productCategories')}>
          <h2>{t('categories')}</h2>
          <button className={!category ? 'selected' : ''} onClick={() => setCategory('')}>{t('allProducts')}</button>
          {categories.map(item => (
            <button key={item} className={category === item ? 'selected' : ''} onClick={() => setCategory(item)}>
              {t(categoryKeys[item] ?? 'allProducts')}
            </button>
          ))}
        </aside>
        <div className="product-grid">
          {products.map(product => (
            <div className="product-card-wrap" key={product.name}>
              {quantityInCart(product) > 0 && <span className="in-cart">{t('inCart', { count: quantityInCart(product) })}</span>}
              <ProductCard store={store} product={product} />
            </div>
          ))}
        </div>
      </div>
    </section>
  )
}

export function StoreProfile() {
  const { slug = '' } = useParams()
  const { catalog } = useCustomerPortal()
  const { t, lang } = useI18n()
  const store = catalog?.stores.find(item => item.slug === slug)
  if (!store) return <p>{t('notFound')}</p>
  return (
    <section className="profile-page">
      <Link to="/shop">{t('backToShop')}</Link>
      <article className="profile-card">
        <p className="eyebrow">{t('storeProfile')}</p>
        <h1>{store.name}</h1>
        <p>{t('storeBy')} <strong>{store.owner}</strong></p>
        <Rating rating={store.rating} reviews={store.reviewCount} />
        <p className="profile-bio">{lang === 'ar' ? store.descriptionAr : store.description}</p>
        <h2>{t('storeReviews')}</h2>
        {store.reviews?.length
          ? store.reviews.map((review, index) => <blockquote key={`${review.createdAt}-${index}`}><strong>{'★'.repeat(review.rating)}</strong><p>{review.comment || t('noWrittenReview')}</p></blockquote>)
          : <p>{t('noStoreReviews')}</p>}
        <h2>{t('bestSellers')}</h2>
        <div className="product-grid">
          {store.products.slice(0, 3).map(product => <ProductCard key={product.name} store={store} product={product} />)}
        </div>
        <Link className="button profile-visit" to={`/shop/stores/${store.slug}`}>{t('visitStore')}</Link>
      </article>
    </section>
  )
}

export function DeliveryProfile() {
  const { slug = '' } = useParams()
  const { catalog } = useCustomerPortal()
  const { t, lang } = useI18n()
  const person = catalog?.deliveryPersonnel.find(item => item.slug === slug)
  if (!person) return <p>{t('notFound')}</p>
  return (
    <section className="profile-page">
      <Link to="/shop">{t('backToShop')}</Link>
      <article className="profile-card delivery-profile">
        <p className="eyebrow">{t('deliveryProfile')}</p>
        <div className="profile-avatar">{person.name.slice(0, 1)}</div>
        <h1>{person.name}</h1>
        <p className="rating">★ {person.rating.toFixed(1)} · {t('deliveriesCount', { count: person.completedDeliveries })}</p>
        <p className="profile-bio">{lang === 'ar' ? person.descriptionAr : person.description}</p>
        <h2>{t('customerReviews')}</h2>
        {person.reviews?.length ? <ul>{person.reviews.map((review, index) => <li key={`${review}-${index}`}>{review}</li>)}</ul> : <p>{t('noReviewsYet')}</p>}
      </article>
    </section>
  )
}
