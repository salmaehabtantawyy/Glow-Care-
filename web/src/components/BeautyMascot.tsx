import { useEffect, useRef, useState } from 'react'
import { useI18n } from '../i18n'
import facewashImage from '../assets/facewash-1.webp'

export default function BeautyMascot() {
  const { t } = useI18n()
  const [blowingKiss, setBlowingKiss] = useState(false)
  const timeout = useRef<number | null>(null)

  useEffect(() => () => {
    if (timeout.current !== null) window.clearTimeout(timeout.current)
  }, [])

  function blowKiss() {
    setBlowingKiss(true)
    if (timeout.current !== null) window.clearTimeout(timeout.current)
    timeout.current = window.setTimeout(() => {
      setBlowingKiss(false)
      timeout.current = null
    }, 1900)
  }

  return (
    <footer className="beauty-footer">
      <div className={`beauty-mascot ${blowingKiss ? 'is-blowing-kiss' : ''}`}>
        <div className="kiss-cloud" aria-hidden="true">
          <span className="kiss kiss-one">💋</span>
          <span className="kiss kiss-two">💕</span>
          <span className="kiss kiss-three">💋</span>
          <span className="kiss kiss-four">💋</span>
          <span className="kiss kiss-five">💕</span>
          <span className="kiss kiss-six">💋</span>
        </div>
        <button className="beauty-mascot-button" type="button" aria-label={t('blowKiss')}
          onPointerEnter={blowKiss} onFocus={blowKiss} onClick={blowKiss}>
          <img src={facewashImage} alt={t('makeupArtist')} />
        </button>
        <p>{t('beautyMascotCaption')}</p>
      </div>
    </footer>
  )
}
