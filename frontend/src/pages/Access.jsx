// Access screens: sign in, create a password from a link, second factor, and account messages.
import { useState } from 'react'
import Icon, { Logo } from '../icons.jsx'
import { auth, authMessage, takeNotice } from '../auth.js'
import { Button, Field } from '../components/ui.jsx'

const MIN_PASSWORD = 12

function Shell({ title, text, children }) {
  return (
    <main className="access">
      <div className="access-card">
        <div className="access-brand">
          <Logo size={38} />
          <div>
            <div className="brand-name">NOVAMED</div>
            <div className="brand-sub">Gestión hospitalaria</div>
          </div>
        </div>
        {title && <h1 className="access-title">{title}</h1>}
        {text && <p className="muted">{text}</p>}
        {children}
      </div>
    </main>
  )
}

const ErrorBanner = ({ children }) => children && (
  <div className="banner error" role="alert"><Icon name="alert" size={16} /><span>{children}</span></div>
)

// Runs an auth action with busy/error state. `action` returns { error } like auth-js does.
function useAction() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState(null)
  const run = async (action) => {
    setBusy(true)
    setError(null)
    try {
      const { error: failure } = (await action()) ?? {}
      if (failure) setError(authMessage(failure))
      return !failure
    } catch (e) {
      setError(authMessage(e))
      return false
    } finally {
      setBusy(false)
    }
  }
  return { busy, error, setError, run }
}

export function AccessMessage({ title, text, busy, action, onAction, onSignOut }) {
  return (
    <Shell title={title}>
      <p className="muted" role={busy ? 'status' : undefined}>{text}</p>
      {(onAction || onSignOut) && (
        <div className="access-actions">
          {onAction && <Button variant="primary" onClick={onAction}>{action}</Button>}
          {onSignOut && <Button variant="ghost" onClick={onSignOut}>Cerrar sesión</Button>}
        </div>
      )}
    </Shell>
  )
}

export function SignIn() {
  const [notice] = useState(takeNotice)
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const { busy, error, run } = useAction()
  const submit = (e) => {
    e.preventDefault()
    run(() => auth.signInWithPassword({ email: email.trim(), password }))
  }
  return (
    <Shell title="Iniciar sesión">
      {notice && !error && <div className="banner" role="status"><Icon name="info" size={16} /><span>{notice}</span></div>}
      <ErrorBanner>{error}</ErrorBanner>
      <form className="form" onSubmit={submit}>
        <Field label="Correo electrónico">
          <input className="input" type="email" name="email" autoComplete="username" required autoFocus value={email} onChange={(e) => setEmail(e.target.value)} />
        </Field>
        <Field label="Contraseña">
          <input className="input" type="password" name="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
        </Field>
        <Button variant="primary" type="submit" disabled={busy}>{busy ? 'Entrando…' : 'Entrar'}</Button>
      </form>
      <p className="access-help">¿Olvidó su contraseña? Pida a un administrador un enlace para crear una nueva.</p>
    </Shell>
  )
}

function CodeField({ value, onChange, autoFocus }) {
  return (
    <Field label="Código de 6 dígitos">
      <input
        className="input num"
        inputMode="numeric"
        autoComplete="one-time-code"
        pattern="[0-9]{6}"
        maxLength={6}
        title="Los 6 dígitos que muestra la aplicación"
        required
        autoFocus={autoFocus}
        value={value}
        onChange={(e) => onChange(e.target.value.replace(/\D/g, ''))}
      />
    </Field>
  )
}

const verifiedFactor = async () => {
  const { data, error } = await auth.mfa.listFactors()
  if (error) throw error
  return data.totp[0] ?? null // listFactors().totp only contains verified factors
}

// The link's code is spent when the form is sent, not when the page opens, so a mail scanner
// or a preview that visits the link cannot use it up.
export function SetPassword({ link, onDone }) {
  const [password, setPassword] = useState('')
  const [repeat, setRepeat] = useState('')
  const [factor, setFactor] = useState(null)
  const [code, setCode] = useState('')
  const [verified, setVerified] = useState(false)
  const { busy, error, setError, run } = useAction()
  const invited = link.type === 'invite'

  const submit = async (e) => {
    e.preventDefault()
    if (password !== repeat) { setError('Las contraseñas no coinciden.'); return }
    if (!verified) {
      let pending = null
      const ok = await run(async () => {
        const { error: failure } = link.tokens
          ? await auth.setSession(link.tokens)
          : await auth.verifyOtp({ token_hash: link.code, type: link.type })
        if (failure) return { error: failure }
        setVerified(true)
        pending = await verifiedFactor()
        return null
      })
      if (!ok) return
      // Accounts with a second factor must pass it before changing the password.
      if (pending) { setFactor(pending); return }
    }
    const ok = await run(async () => {
      if (factor) {
        const { error: failure } = await auth.mfa.challengeAndVerify({ factorId: factor.id, code })
        if (failure) return { error: failure }
        setFactor(null)
      }
      return auth.updateUser({ password })
    })
    if (ok) onDone()
  }

  return (
    <Shell
      title={invited ? 'Active su cuenta' : 'Cree una contraseña nueva'}
      text={`Elija una contraseña de al menos ${MIN_PASSWORD} caracteres que no use en otro sitio.`}
    >
      <ErrorBanner>{error}</ErrorBanner>
      <form className="form" onSubmit={submit}>
        <Field label="Contraseña nueva">
          <input className="input" type="password" autoComplete="new-password" minLength={MIN_PASSWORD} maxLength={72} required autoFocus value={password} onChange={(e) => setPassword(e.target.value)} />
        </Field>
        <Field label="Repita la contraseña">
          <input className="input" type="password" autoComplete="new-password" required value={repeat} onChange={(e) => setRepeat(e.target.value)} />
        </Field>
        {factor && <CodeField value={code} onChange={setCode} autoFocus />}
        <Button variant="primary" type="submit" disabled={busy}>{busy ? 'Guardando…' : factor ? 'Confirmar código' : 'Guardar contraseña'}</Button>
      </form>
      <a className="access-help" href="#/panel">Ir al inicio de sesión</a>
    </Shell>
  )
}

// Required for administrators. First time: scan the QR code; afterwards: just the code.
export function SecondFactor({ onSignOut }) {
  const [step, setStep] = useState(null) // { id, qr?, secret? }
  const [code, setCode] = useState('')
  const { busy, error, run } = useAction()

  const start = () => run(async () => {
    const existing = await verifiedFactor()
    if (existing) { setStep({ id: existing.id }); return null }
    // Leftovers from an unfinished setup would block a new one.
    const { data: factors } = await auth.mfa.listFactors()
    for (const f of factors?.all ?? []) if (f.status === 'unverified') await auth.mfa.unenroll({ factorId: f.id })
    const { data, error: failure } = await auth.mfa.enroll({ factorType: 'totp', issuer: 'NOVAMED' })
    if (failure) return { error: failure }
    setStep({ id: data.id, qr: data.totp.qr_code, secret: data.totp.secret })
    return null
  })
  // On success the session is upgraded and SessionProvider moves on by itself.
  const verify = async (e) => {
    e.preventDefault()
    if (!await run(() => auth.mfa.challengeAndVerify({ factorId: step.id, code }))) setCode('')
  }

  return (
    <Shell
      title="Verificación en dos pasos"
      text={step?.qr ? 'Escanee el código con una aplicación de autenticación (Google Authenticator, Microsoft Authenticator, 1Password…) y escriba los 6 dígitos que muestre.'
        : step ? 'Escriba el código que muestra su aplicación de autenticación.'
          : 'Las cuentas de administración necesitan un segundo paso además de la contraseña. Tenga a mano su teléfono.'}
    >
      <ErrorBanner>{error}</ErrorBanner>
      {step ? (
        <form className="form" onSubmit={verify}>
          {step.qr && (
            <div className="access-qr">
              <img src={step.qr} width={184} height={184} alt="Código QR para la aplicación de autenticación" />
              <p className="hint">¿No puede escanearlo? Escriba esta clave en la aplicación:<br /><code>{step.secret}</code></p>
            </div>
          )}
          <CodeField value={code} onChange={setCode} autoFocus />
          <Button variant="primary" type="submit" disabled={busy}>{busy ? 'Comprobando…' : 'Verificar'}</Button>
        </form>
      ) : (
        <Button variant="primary" onClick={start} disabled={busy}>{busy ? 'Un momento…' : 'Continuar'}</Button>
      )}
      <Button variant="ghost" onClick={onSignOut}>Cerrar sesión</Button>
    </Shell>
  )
}
