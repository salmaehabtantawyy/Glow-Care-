import { useEffect, useState } from 'react'
import { Link, NavLink, Navigate, Route, Routes, useNavigate } from 'react-router-dom'
import { api, ApiError, toErrors, type Config, type FieldError, type Me } from './api'
import { useI18n } from './i18n'
import { Errors } from './ui'
import BeautyMascot from './components/BeautyMascot'
import Account from './pages/Account'
import Admin from './pages/Admin'
import { CustomerCart, CustomerComplaint, CustomerOrders, CustomerPortal, CustomerSettings } from './pages/CustomerPortal'
import Login from './pages/Login'
import Register from './pages/Register'
import { DeliveryProfile, StoreDirectory, StoreProfile, Storefront } from './pages/StorePages'
import Verify from './pages/Verify'
import LandingHero from './pages/LandingHero'
import StoreOwnerDashboard from './pages/StoreOwnerDashboard'
import DeliveryDashboard from './pages/DeliveryDashboard'

export default function App() {
  const { t, toggle } = useI18n()
  const navigate = useNavigate()
  const [config, setConfig] = useState<Config | null>(null)
  const [me, setMe] = useState<Me | null | undefined>(undefined)
  const [errors, setErrors] = useState<FieldError[]>([])

  useEffect(() => {
    api<Config>('/config').then(setConfig).catch(e => setErrors(toErrors(e)))
    api<Me>('/me').then(setMe).catch(e => {
      setMe(null)
      if (!(e instanceof ApiError && e.status === 401)) setErrors(toErrors(e))
    })
  }, [])

  async function logout() {
    try { await api('/logout', {}); setMe(null); navigate('/') }
    catch (e) { setErrors(toErrors(e)) }
  }

  return (
    <>
      <header>
        <Link className="logo" to="/">Glow<span>Care</span></Link>
        <nav>
          <NavLink to="/" end>{t('home')}</NavLink>
          {me ? <>
            <NavLink to="/account">{t('account')}</NavLink>
            {me.role === 'Customer' && <NavLink to="/shop">{t('shop')}</NavLink>}
            {me.role === 'StoreOwner' && <NavLink to="/store/dashboard">{t('storeDashboard')}</NavLink>}
            {me.role === 'DeliveryPersonnel' && <NavLink to="/delivery/dashboard">{t('deliveryDashboard')}</NavLink>}
            {me.role === 'Administrator' && <NavLink to="/admin">{t('approvals')}</NavLink>}
            <button className="link" onClick={logout}>{t('logout')}</button>
          </> : <>
            <NavLink to="/register">{t('register')}</NavLink>
            <NavLink to="/login">{t('login')}</NavLink>
          </>}
          <button className="secondary small" onClick={toggle}>{t('switchLanguage')}</button>
        </nav>
      </header>
      <main>
        <Errors errors={errors} />
        {!config || me === undefined ? (errors.length === 0 && <p>{t('loading')}</p>) : (
          <Routes>
            <Route path="/" element={
              me?.role === 'Customer' ? <Navigate to="/shop" replace /> :
                me?.role === 'StoreOwner' && me.canOperate ? <Navigate to="/store/dashboard" replace /> :
                  me?.role === 'DeliveryPersonnel' && me.canOperate ? <Navigate to="/delivery/dashboard" replace /> :
                    <LandingHero signedIn={me !== null} />} />
            <Route path="/register" element={<Register config={config} />} />
            <Route path="/verify" element={<Verify />} />
            <Route path="/login" element={<Login onLogin={setMe} />} />
            <Route path="/admin/login" element={
              me?.role === 'Administrator' ? <Navigate to="/admin" replace /> :
                <Login onLogin={setMe} adminOnly />
            } />
            <Route path="/account" element={me ? <Account me={me} config={config} /> : <Navigate to="/login" replace />} />
            <Route path="/admin" element={
              !me ? <Navigate to="/admin/login" replace /> :
                me.role === 'Administrator' ? <Admin config={config} /> : <p>{t('adminOnly')}</p>} />
            <Route path="/store/dashboard" element={me?.role === 'StoreOwner' && me.canOperate ? <StoreOwnerDashboard config={config} /> : <Navigate to="/account" replace />} />
            <Route path="/delivery/dashboard" element={me?.role === 'DeliveryPersonnel' && me.canOperate ? <DeliveryDashboard /> : <Navigate to="/account" replace />} />
            <Route element={me?.role === 'Customer' ? <CustomerPortal me={me} config={config} /> : <Navigate to="/login" replace />}>
              <Route path="/shop" element={<StoreDirectory />} />
              <Route path="/shop/stores/:slug" element={<Storefront />} />
              <Route path="/shop/stores/:slug/profile" element={<StoreProfile />} />
              <Route path="/shop/delivery/:slug" element={<DeliveryProfile />} />
              <Route path="/cart" element={<CustomerCart />} />
              <Route path="/orders" element={<CustomerOrders />} />
              <Route path="/complaints" element={<CustomerComplaint />} />
              <Route path="/settings" element={me ? <CustomerSettings me={me} /> : null} />
            </Route>
            <Route path="*" element={<p>{t('notFound')}</p>} />
          </Routes>
        )}
      </main>
      <BeautyMascot />
    </>
  )
}
