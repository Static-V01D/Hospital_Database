import { useEffect, useRef, useState } from 'react'
import Icon, { Logo } from './icons.jsx'
import { DEMO, initials } from './api.js'
import { ROLE_LABEL, signOut } from './auth.js'
import { useAccount, useCan } from './components/account.js'
import { IconButton } from './components/ui.jsx'
import Dashboard from './pages/Dashboard.jsx'
import Appointments from './pages/Appointments.jsx'
import Patients from './pages/Patients.jsx'
import Doctors from './pages/Doctors.jsx'
import Consultations from './pages/Consultations.jsx'
import Specialties from './pages/Specialties.jsx'
import Users from './pages/Users.jsx'

// Hash router: #/citas?nueva=1  →  { page: 'citas', query: URLSearchParams }
const ROUTES = [
  { page: 'panel', label: 'Panel general', icon: 'dashboard', component: Dashboard, group: 'Principal' },
  { page: 'citas', label: 'Citas', icon: 'calendar', component: Appointments, group: 'Principal' },
  { page: 'pacientes', label: 'Pacientes', icon: 'users', component: Patients, group: 'Principal' },
  { page: 'consultas', label: 'Consultas', icon: 'clipboard', component: Consultations, group: 'Clínica', can: 'consultas.ver' },
  { page: 'doctores', label: 'Médicos', icon: 'stethoscope', component: Doctors, group: 'Clínica', can: 'directorio' },
  { page: 'especialidades', label: 'Especialidades', icon: 'layers', component: Specialties, group: 'Clínica', can: 'directorio' },
  { page: 'usuarios', label: 'Usuarios', icon: 'lock', component: Users, group: 'Administración', can: 'usuarios' },
]

const parseHash = () => {
  const [path, qs] = window.location.hash.replace(/^#\/?/, '').split('?')
  const page = ROUTES.some((r) => r.page === path) ? path : 'panel'
  return { page, query: new URLSearchParams(qs || '') }
}

function navigate(page, params) {
  const qs = params ? `?${new URLSearchParams(params)}` : ''
  window.location.hash = `/${page}${qs}`
}

function useRoute() {
  const [route, setRoute] = useState(parseHash)
  useEffect(() => {
    const on = () => setRoute(parseHash())
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  return route
}

export default function App() {
  const route = useRoute()
  const [menuOpen, setMenuOpen] = useState(false)
  const sidebarRef = useRef(null)
  const menuBtnRef = useRef(null)
  const account = useAccount()
  const can = useCan()
  // A page outside the account's role falls back to the dashboard.
  const routes = ROUTES.filter((r) => can(r.can))
  const current = routes.find((r) => r.page === route.page) ?? routes[0]
  const Page = current.component

  useEffect(() => {
    window.scrollTo(0, 0)
    document.title = `${current.label} · NOVAMED`
  }, [route.page, current.label])

  // Mobile drawer: move focus into it on open; Escape closes it and returns focus to the menu button.
  useEffect(() => {
    if (!menuOpen) return
    const t = setTimeout(() => {
      const nav = sidebarRef.current
      ;(nav?.querySelector('.nav-item.active') ?? nav?.querySelector('.nav-item'))?.focus()
    }, 30)
    const onKey = (e) => {
      if (e.key !== 'Escape') return
      setMenuOpen(false)
      menuBtnRef.current?.focus()
    }
    document.addEventListener('keydown', onKey)
    return () => {
      clearTimeout(t)
      document.removeEventListener('keydown', onKey)
    }
  }, [menuOpen])

  const groups = [...new Set(routes.map((r) => r.group))]
  const todayRaw = new Date().toLocaleDateString('es-PR', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' })
  const today = todayRaw.charAt(0).toUpperCase() + todayRaw.slice(1)

  return (
    <div className="app">
      <aside id="app-sidebar" ref={sidebarRef} className={`sidebar${menuOpen ? ' open' : ''}`} aria-label="Navegación principal">
        <a className="brand" href="#/panel" style={{ textDecoration: 'none', color: 'inherit' }}>
          <Logo size={38} />
          <div>
            <div className="brand-name">NOVAMED</div>
            <div className="brand-sub">Gestión hospitalaria</div>
          </div>
        </a>
        {groups.map((g) => (
          <div key={g}>
            <div className="nav-label">{g}</div>
            <nav className="nav">
              {routes.filter((r) => r.group === g).map((r) => (
                <a key={r.page} href={`#/${r.page}`} className={`nav-item${r.page === current.page ? ' active' : ''}`} aria-current={r.page === current.page ? 'page' : undefined} onClick={() => setMenuOpen(false)}>
                  <Icon name={r.icon} size={18} />
                  {r.label}
                </a>
              ))}
            </nav>
          </div>
        ))}
        <div className="sidebar-foot">
          {DEMO && (
            <div className="status-pill" title="Se muestran datos de ejemplo.">
              <span className="status-dot demo" />
              Modo demostración
            </div>
          )}
        </div>
      </aside>
      {menuOpen && <div className="scrim" onClick={() => setMenuOpen(false)} />}

      <div className="main">
        <header className="topbar">
          <button
            type="button"
            ref={menuBtnRef}
            className="btn btn-icon menu-btn"
            aria-label="Abrir menú"
            aria-expanded={menuOpen}
            aria-controls="app-sidebar"
            onClick={() => setMenuOpen(true)}
          >
            <Icon name="menu" size={20} />
          </button>
          <div className="crumbs">
            <span className="hide-sm">NOVAMED</span>
            <Icon name="chevronRight" size={14} className="hide-sm" />
            <strong>{current.label}</strong>
          </div>
          <div className="topbar-right">
            <span className="topbar-date">{today}</span>
            <div className="user-chip">
              <span className="avatar sm c0">{initials({ nombre: account.nombre, apellido: account.nombre.split(' ').slice(1).join(' ') })}</span>
              <div className="meta">
                <div className="who">{account.nombre}</div>
                <div className="role">{ROLE_LABEL[account.rol]}</div>
              </div>
            </div>
            {!DEMO && <IconButton icon="logout" label="Cerrar sesión" onClick={() => signOut()} />}
          </div>
        </header>

        <main className="content">
          {DEMO && (
            <div className="banner" role="note">
              <Icon name="info" size={18} />
              <span>Se muestran <strong>datos de demostración</strong>. Los cambios no se guardan.</span>
            </div>
          )}
          <Page key={current.page} query={route.query} navigate={navigate} />
        </main>
      </div>
    </div>
  )
}
