// API client. Talks to the ASP.NET backend through the Vite proxy (/api -> :5198).

import { accessToken, signOut } from './auth.js'

const BASE = import.meta.env.VITE_API_URL ?? '/api'

export const RESOURCES = {
  pacientes: { path: 'Pacientes', id: 'idPaciente' },
  doctores: { path: 'Doctores', id: 'idDoctor' },
  especialidades: { path: 'Especialidades', id: 'idEspecialidad' },
  citas: { path: 'Citas', id: 'idCita' },
  consultas: { path: 'Consultas', id: 'idConsulta' },
  usuarios: { path: 'Usuarios', id: 'idUsuario' },
}

// Explicit and development-only: a production build always talks to the real API, and when
// the API fails it shows an error, never invented patients.
export const DEMO = import.meta.env.DEV && import.meta.env.VITE_DEMO === 'true'

// Error with the server's explanation. The API answers problem+json: "title" is only the
// category ("Conflicto"); "detail" says what happened, so it goes first.
function apiError(status, text, fallback) {
  let msg = fallback
  try {
    const data = JSON.parse(text)
    msg = data.detail || data.title || data.message || msg
  } catch { /* non-JSON body */ }
  return Object.assign(new Error(msg), { status })
}

async function send(path, method = 'GET', body) {
  let res
  try {
    const token = await accessToken()
    res = await fetch(`${BASE}/${path}`, {
      method,
      headers: {
        ...(token && { Authorization: `Bearer ${token}` }),
        ...(body && { 'Content-Type': 'application/json' }),
      },
      body: body ? JSON.stringify(body) : undefined,
    })
  } catch {
    throw new Error('No se pudo conectar con el servidor. Inténtelo de nuevo.')
  }
  if (!res.ok) {
    if (res.status === 401) signOut('Su sesión terminó. Inicie sesión de nuevo.')
    const text = await res.text().catch(() => '')
    throw apiError(res.status, text, res.status >= 500 ? `Error del servidor (${res.status})` : `Error ${res.status}`)
  }
  return res.status === 204 ? null : res.json().catch(() => null)
}

const request = async (key, method = 'GET', id, body) => {
  if (DEMO) return (await import('./demo.js')).demoCall(key, method, id, body)
  return send(`${RESOURCES[key].path}${id != null ? `/${id}` : ''}`, method, body)
}

export const api = {
  list: (key) => request(key),
  create: (key, body) => request(key, 'POST', null, body),
  update: (key, id, body) => request(key, 'PUT', id, body),
  remove: (key, id) => request(key, 'DELETE', id),
  // { nombre, rol, estado }: rol is null until the account can work.
  me: () => send('Yo'),
  // One-time link so the person can create a new password.
  userLink: (id) => send(`Usuarios/${id}/enlace`, 'POST'),
  // Everything the dashboard shows, computed by the server in one request.
  panel: async (hoy) => {
    if (DEMO) return (await import('./demo.js')).demoPanel(hoy)
    return send(`Panel/resumen?hoy=${hoy}`)
  },
}

// ---------- formatting helpers ----------
export const fullName = (p) => (p ? `${p.nombre} ${p.apellido}` : '—')
export const initials = (p) => (p ? `${p.nombre?.[0] ?? ''}${p.apellido?.[0] ?? ''}`.toUpperCase() : '?')
export const dateOnly = (iso) => (iso ? String(iso).slice(0, 10) : '')
export const fmtDate = (iso, opts = { day: 'numeric', month: 'short', year: 'numeric' }) => {
  if (!iso) return '—'
  const [y, m, d] = dateOnly(iso).split('-').map(Number)
  return new Date(y, m - 1, d).toLocaleDateString('es-PR', opts)
}
export const fmtTime = (hms) => {
  if (!hms) return '—'
  const [h, m] = hms.split(':').map(Number)
  return new Date(2000, 0, 1, h, m).toLocaleTimeString('es-PR', { hour: 'numeric', minute: '2-digit' })
}
export const fmtPhone = (t) => (t && /^\d{10}$/.test(t) ? `(${t.slice(0, 3)}) ${t.slice(3, 6)}-${t.slice(6)}` : t || '—')
export const age = (iso) => {
  if (!iso) return null
  const [y, m, d] = dateOnly(iso).split('-').map(Number)
  const b = new Date(y, m - 1, d) // local date — avoids UTC off-by-one
  const n = new Date()
  let a = n.getFullYear() - b.getFullYear()
  if (n < new Date(n.getFullYear(), b.getMonth(), b.getDate())) a--
  return a
}
export const todayISO = () => {
  const d = new Date()
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}
