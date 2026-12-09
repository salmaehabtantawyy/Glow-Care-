import type { Config, Me } from '../api'
import { useI18n } from '../i18n'

export default function Account({ me, config }: { me: Me; config: Config }) {
  const { t, lang } = useI18n()
  return (
    <section className="card">
      <h1>{me.name}</h1>
      <dl>
        <dt>{t('email')}</dt><dd><bdi>{me.email}</bdi></dd>
        <dt>{t('accountType')}</dt><dd>{t(me.role)}</dd>
        {me.storeName && <><dt>{t('storeName')}</dt><dd>{me.storeName}</dd></>}
        {me.workingArea && <><dt>{t('workingArea')}</dt><dd>{config.areas.find(a => a.code === me.workingArea)?.[lang] ?? me.workingArea}</dd></>}
        <dt>{t('status')}</dt><dd><span className={`badge ${me.approval}`}>{t(`approval_${me.approval}`)}</span></dd>
        {me.rejectionReason && <><dt>{t('rejectionReason')}</dt><dd>{me.rejectionReason}</dd></>}
      </dl>
      {me.approval === 'Pending' && <p>{t('pendingNote')}</p>}
    </section>
  )
}
