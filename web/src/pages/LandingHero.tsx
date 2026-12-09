import { Link } from 'react-router-dom'
import { useI18n } from '../i18n'

export default function LandingHero({ signedIn }: { signedIn: boolean }) {
  const { t } = useI18n()
  return (
    <section className="landing-hero">
      <div className="landing-copy">
        <p className="landing-eyebrow">{t('landingEyebrow')}</p>
        <h1>{t('landingHeadline')}</h1>
        <p className="landing-description">{t('landingDescription')}</p>
        <div className="landing-actions">
          <Link className="button" to={signedIn ? '/account' : '/register'}>
            {signedIn ? t('account') : t('landingCta')}
          </Link>
          {!signedIn && <Link className="landing-login" to="/login">{t('login')}</Link>}
        </div>
        <p className="landing-note">{t('landingNote')}</p>
      </div>
      <div className="landing-art" role="img" aria-label={t('landingArt')} />
      <span className="landing-sticker" aria-hidden="true">A little<br />more glow</span>
    </section>
  )
}
