// Who is using the app. Children only render with an account that can work; until then the
// matching access screen is shown (sign in, second factor, no access).
import { useEffect, useState } from 'react'
import { auth, signOut, watchInactivity } from '../auth.js'
import { DEMO, api } from '../api.js'
import { AccountCtx } from './account.js'
import { AccessMessage, SecondFactor, SetPassword, SignIn } from '../pages/Access.jsx'

// "aal" says whether this session already passed the second factor.
const claims = (token) => {
  try {
    return JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')))
  } catch {
    return {}
  }
}

const LINK_TYPES = ['invite', 'recovery']

// Two kinds of link open the "create a password" screen:
//   #/acceso?tipo=invite&codigo=…                      created in the Users page
//   #access_token=…&refresh_token=…&type=recovery      e-mails sent from the Supabase panel
// A used or expired e-mail link arrives as #error=…&error_code=otp_expired
const parseLink = () => {
  const mail = new URLSearchParams(window.location.hash.replace(/^#/, ''))
  if (mail.get('error_code')) return { expired: true }
  if (mail.get('access_token') && mail.get('refresh_token') && LINK_TYPES.includes(mail.get('type'))) {
    return { type: mail.get('type'), tokens: { access_token: mail.get('access_token'), refresh_token: mail.get('refresh_token') } }
  }
  const [path, qs] = window.location.hash.replace(/^#\/?/, '').split('?')
  if (path !== 'acceso') return null
  const q = new URLSearchParams(qs)
  const type = q.get('tipo')
  return LINK_TYPES.includes(type) && q.get('codigo') ? { type, code: q.get('codigo') } : null
}

// Read once at load; the session in an e-mail link must not stay in the address bar or history.
const initialLink = parseLink()
if (initialLink?.tokens || initialLink?.expired) window.history.replaceState(null, '', '#/panel')

export function SessionProvider({ children }) {
  if (DEMO) return <AccountCtx.Provider value={{ nombre: 'Modo demostración', rol: 'admin' }}>{children}</AccountCtx.Provider>
  return <RealSession>{children}</RealSession>
}

function RealSession({ children }) {
  const [link, setLink] = useState(initialLink)
  const [sessionKey, setSessionKey] = useState(undefined) // undefined: still reading storage
  const [account, setAccount] = useState(null) // { key, nombre, rol, estado } or { key, error }

  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const { data } = auth.onAuthStateChange((_event, session) => {
      // Changes with the user or the assurance level, not with every token refresh.
      setSessionKey(session ? `${session.user.id}:${claims(session.access_token).aal}` : null)
    })
    const onHash = () => setLink(parseLink())
    window.addEventListener('hashchange', onHash)
    return () => {
      data.subscription.unsubscribe()
      window.removeEventListener('hashchange', onHash)
    }
  }, [])

  useEffect(() => {
    if (!sessionKey) return undefined
    let stale = false
    api.me().then(
      (me) => { if (!stale) setAccount({ key: sessionKey, ...me }) },
      (e) => { if (!stale) setAccount({ key: sessionKey, error: e.message }) },
    )
    return () => { stale = true }
  }, [sessionKey, attempt])

  const signedIn = Boolean(sessionKey)
  useEffect(() => (signedIn ? watchInactivity() : undefined), [signedIn])

  if (link?.expired) {
    return (
      <AccessMessage
        title="El enlace ya no sirve"
        text="Venció o ya se usó. Pida uno nuevo y ábralo una sola vez."
        action="Ir al inicio de sesión"
        onAction={() => setLink(null)}
      />
    )
  }
  if (link) {
    return <SetPassword key={link.code ?? 'correo'} link={link} onDone={() => { window.location.hash = '/panel'; setLink(null) }} />
  }
  if (sessionKey === null) return <SignIn />
  // A result from a previous session or assurance level does not count.
  const current = account?.key === sessionKey ? account : null
  if (!current) return <AccessMessage busy text="Comprobando la sesión…" />
  if (current.error) {
    return <AccessMessage title="No se pudo comprobar la sesión" text={current.error} action="Reintentar" onAction={() => { setAccount(null); setAttempt((n) => n + 1) }} onSignOut={() => signOut()} />
  }
  if (current.estado === 'falta_segundo_factor') return <SecondFactor onSignOut={() => signOut()} />
  if (current.estado !== 'activa') {
    return (
      <AccessMessage
        title="Su cuenta no tiene acceso"
        text="Pida a un administrador de NOVAMED que active su cuenta."
        onSignOut={() => signOut()}
      />
    )
  }
  return <AccountCtx.Provider value={current}>{children}</AccountCtx.Provider>
}
