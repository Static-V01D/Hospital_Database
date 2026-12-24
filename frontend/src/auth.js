// Sign-in client (Supabase Auth). It only handles credentials and tokens; what each account
// may do is decided by the API on every request.
import { AuthClient } from '@supabase/auth-js'

// Public by design: they identify the project and grant nothing by themselves.
const SUPABASE_URL = import.meta.env.VITE_SUPABASE_URL ?? 'https://tlwxeoegldvwluwwqgmb.supabase.co'
const PUBLISHABLE_KEY = import.meta.env.VITE_SUPABASE_KEY ?? 'sb_publishable_c_rhRfK31Tn6zEvjxWXfSQ_bsu_Nq6k'

export const auth = new AuthClient({
  url: `${SUPABASE_URL}/auth/v1`,
  headers: { apikey: PUBLISHABLE_KEY },
  storageKey: 'novamed-sesion',
  storage: window.sessionStorage, // shared computers: closing the tab ends the session
  autoRefreshToken: true,
  persistSession: true,
  detectSessionInUrl: false,
})

export const accessToken = async () => (await auth.getSession()).data.session?.access_token ?? null

// ---------- sign-out, with the reason shown on the sign-in screen ----------
let notice = null
export const takeNotice = () => {
  const n = notice
  notice = null
  return n
}
export async function signOut(reason = null) {
  notice = reason
  sessionStorage.removeItem(LAST_KEY)
  // 'local': only this browser. Even if the network fails the local session is dropped.
  await auth.signOut({ scope: 'local' })
}

// ---------- inactivity ----------
const LAST_KEY = 'novamed-actividad'
const IDLE_MS = 15 * 60 * 1000
const ACTIVITY = ['pointerdown', 'keydown', 'wheel', 'touchstart']

// Signs out after 15 minutes without use. The last-use time survives a reload, and is checked
// before being refreshed, so waking a sleeping computer does not revive an old session.
export function watchInactivity() {
  const expired = () => Date.now() - Number(sessionStorage.getItem(LAST_KEY) ?? Date.now()) > IDLE_MS
  const check = () => {
    if (!expired()) return false
    signOut('Cerramos la sesión tras 15 minutos sin actividad.')
    return true
  }
  const touch = () => { if (!check()) sessionStorage.setItem(LAST_KEY, String(Date.now())) }
  touch()
  const timer = setInterval(check, 15_000)
  ACTIVITY.forEach((e) => window.addEventListener(e, touch, { passive: true }))
  return () => {
    clearInterval(timer)
    ACTIVITY.forEach((e) => window.removeEventListener(e, touch))
  }
}

// ---------- roles ----------
export const ROLE_LABEL = { admin: 'Administración', recepcion: 'Recepción', medico: 'Médico' }

// Mirrors the API's rules (docs/api-design.md) so the UI only offers what will work.
const GRANTS = {
  admin: ['directorio', 'pacientes', 'citas', 'doctores', 'especialidades', 'consultas', 'consultas.ver', 'consultas.borrar', 'usuarios'],
  recepcion: ['directorio', 'pacientes', 'citas'],
  medico: ['consultas', 'consultas.ver'],
}
export const allows = (role, permission) => !permission || Boolean(GRANTS[role]?.includes(permission))

// ---------- messages ----------
const MESSAGES = {
  invalid_credentials: 'El correo o la contraseña no son correctos.',
  email_not_confirmed: 'La cuenta aún no está activada. Use el enlace de invitación.',
  over_request_rate_limit: 'Demasiados intentos. Espere unos minutos e inténtelo de nuevo.',
  mfa_verification_failed: 'El código no es correcto. Escriba el que aparece ahora en la aplicación.',
  mfa_challenge_expired: 'El código venció. Escriba el que aparece ahora en la aplicación.',
  otp_expired: 'El enlace venció o ya se usó. Pida uno nuevo a un administrador.',
  weak_password: 'La contraseña es demasiado débil. Use una más larga y menos común.',
  same_password: 'Use una contraseña distinta de la anterior.',
  user_banned: 'Esta cuenta está bloqueada.',
}
export const authMessage = (error) => MESSAGES[error?.code]
  ?? (error?.name === 'AuthRetryableFetchError' ? 'No se pudo conectar con el servicio de acceso. Inténtelo de nuevo.' : 'No se pudo completar la operación. Inténtelo de nuevo.')
