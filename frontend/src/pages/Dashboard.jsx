// Panel general — daily overview for the front desk: key counts, today's agenda
// (or the next appointments when today is free), workload per specialty and the
// latest recorded consultations. Read-only page; the server computes everything in
// one request (GET /api/Panel/resumen).
import { useEffect, useMemo, useState } from 'react'
import Icon from '../icons.jsx'
import { Badge, Button, Card, EmptyState, ErrorState, PageHeader, Person, StatCard, usePanel } from '../components/ui.jsx'
import { useCan } from '../components/account.js'
import { dateOnly, fmtDate, fmtTime, fullName, todayISO } from '../api.js'

const MAX_SPECIALTIES = 6

// ---------------- helpers ----------------
const plural = (n, one, many) => `${n} ${n === 1 ? one : many}`
const capitalize = (s) => (s ? s.charAt(0).toUpperCase() + s.slice(1) : s)

function greetingFor(hour) {
  if (hour >= 5 && hour < 12) return 'Buenos días'
  if (hour >= 12 && hour < 19) return 'Buenas tardes'
  return 'Buenas noches'
}

// Shared appointment-status rule (same as the Citas page).
function citaStatus(cita, attended, today) {
  if (attended) return { label: 'Atendida', tone: 'green' }
  const f = dateOnly(cita.fecha)
  if (f < today) return { label: 'Sin registrar', tone: 'amber' }
  if (f === today) return { label: 'Hoy', tone: 'blue' }
  return { label: 'Programada', tone: 'brand' }
}

// "8:30 a. m." → { t: '8:30', d: 'a. m.' } so it fits the narrow time block.
function splitTime(hms) {
  const s = fmtTime(hms)
  const m = s.match(/^(\d{1,2}:\d{2})\s*(.*)$/)
  return m ? { t: m[1], d: m[2] } : { t: s, d: '' }
}

// Short date; adds the year only when it differs from the current one.
function shortDate(iso, today) {
  if (!iso) return '—'
  const sameYear = dateOnly(iso).slice(0, 4) === today.slice(0, 4)
  return fmtDate(iso, sameYear ? { day: 'numeric', month: 'short' } : undefined)
}

// ---------------- small presentational pieces ----------------
function LinkAction({ children, onClick, label }) {
  return (
    <button type="button" className="link-btn" onClick={onClick} aria-label={label}>
      {children}
      <Icon name="arrowRight" size={14} />
    </button>
  )
}

function DoctorName({ doctor }) {
  return (
    <span className="row cell-sub hide-sm" style={{ gap: 6, whiteSpace: 'nowrap' }} title="Médico asignado">
      <Icon name="stethoscope" size={14} />
      {doctor ? fullName(doctor) : 'Médico no asignado'}
    </span>
  )
}

function AgendaItem({ cita }) {
  const { t, d } = splitTime(cita.hora)
  return (
    <div className="list-item" role="listitem">
      <div className="time-block">
        <div className="t">{t}</div>
        {d && <div className="d">{d}</div>}
      </div>
      <div className="vline hide-sm" />
      <div style={{ flex: 1, minWidth: 0 }}>
        <Person person={cita.paciente} sub={cita.motivo || 'Sin motivo indicado'} />
      </div>
      <DoctorName doctor={cita.medico} />
      <Badge tone={cita.status.tone} dot>{cita.status.label}</Badge>
    </div>
  )
}

function UpcomingItem({ cita }) {
  return (
    <div className="list-item" role="listitem">
      <div className="date-tile" title={capitalize(fmtDate(cita.fecha, { weekday: 'long', day: 'numeric', month: 'long' }))}>
        <div className="m">{fmtDate(cita.fecha, { month: 'short' }).replace('.', '')}</div>
        <div className="dd">{fmtDate(cita.fecha, { day: 'numeric' })}</div>
      </div>
      <div style={{ flex: 1, minWidth: 0 }}>
        <Person person={cita.paciente} sub={`${fmtTime(cita.hora)} · ${cita.motivo || 'Sin motivo indicado'}`} />
      </div>
      <DoctorName doctor={cita.medico} />
      <Badge tone={cita.status.tone} dot>{cita.status.label}</Badge>
    </div>
  )
}

function ListSkeleton({ rows = 4, lead = true }) {
  return (
    <div className="list" aria-hidden="true">
      {Array.from({ length: rows }, (_, i) => (
        <div className="list-item" key={i}>
          {lead && <div className="skeleton" style={{ width: 48, height: 14, flex: 'none' }} />}
          <div className="skeleton" style={{ width: 36, height: 36, borderRadius: '50%', flex: 'none' }} />
          <div className="stack" style={{ flex: 1, gap: 8 }}>
            <div className="skeleton" style={{ width: `${62 - i * 8}%` }} />
            <div className="skeleton" style={{ width: `${40 + i * 6}%`, height: 10 }} />
          </div>
          <div className="skeleton hide-sm" style={{ width: 72, height: 22, borderRadius: 999, flex: 'none' }} />
        </div>
      ))}
    </div>
  )
}

function LoadSkeleton() {
  return (
    <div className="card-body stack" style={{ gap: 18 }} aria-hidden="true">
      {[0, 1, 2, 3].map((i) => (
        <div className="stack" style={{ gap: 8 }} key={i}>
          <div className="row-between">
            <div className="skeleton" style={{ width: `${48 - i * 6}%` }} />
            <div className="skeleton" style={{ width: 52 }} />
          </div>
          <div className="skeleton" style={{ height: 8, borderRadius: 999 }} />
        </div>
      ))}
    </div>
  )
}

const footSkeleton = <span className="skeleton" style={{ display: 'block', width: 120, height: 12, margin: '3px 0 4px' }} />

// ---------------- page ----------------
export default function Dashboard({ navigate }) {
  const can = useCan()
  // Kept in state so render stays pure. It is refreshed every minute and when
  // the tab regains focus, so a screen left open overnight rolls over to the
  // new day and the greeting follows the time of day.
  const [clock, setClock] = useState(() => ({ today: todayISO(), hour: new Date().getHours() }))
  const { today } = clock
  const { data, loading, error, reload } = usePanel(today)

  useEffect(() => {
    const tick = () => {
      const next = { today: todayISO(), hour: new Date().getHours() }
      setClock((prev) => (prev.today === next.today && prev.hour === next.hour ? prev : next))
    }
    const onVisible = () => {
      if (document.visibilityState === 'visible') tick()
    }
    const id = setInterval(tick, 60_000)
    window.addEventListener('focus', tick)
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      clearInterval(id)
      window.removeEventListener('focus', tick)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [])

  const view = useMemo(() => {
    const decorate = (c) => ({ ...c, status: citaStatus(c, c.atendida, today) })
    const load = data?.cargaPorEspecialidad ?? []
    return {
      todayCitas: (data?.citasHoy ?? []).map(decorate),
      upcoming: (data?.proximas ?? []).map(decorate),
      todayAttended: (data?.citasHoy ?? []).filter((c) => c.atendida).length,
      nextWeek: data?.citasProximos7Dias ?? 0,
      weekEnd: data?.finSemana,
      activePatients: data?.pacientesConCitaActiva ?? 0,
      specialtiesInUse: data?.especialidadesEnUso ?? 0,
      load,
      maxLoad: Math.max(0, ...load.map((x) => x.citas)),
      recent: data?.consultasRecientes ?? [],
      totalPacientes: data?.totalPacientes ?? 0,
      totalDoctores: data?.totalDoctores ?? 0,
    }
  }, [data, today])

  const greeting = greetingFor(clock.hour)
  const nToday = view.todayCitas.length
  const subtitle = loading
    ? 'Preparando el resumen del día…'
    : error
      ? 'Resumen de la actividad de la clínica.'
      : nToday === 0
        ? 'No hay citas programadas para hoy.'
        : `Hay ${plural(nToday, 'cita programada', 'citas programadas')} para hoy.`

  const header = (
    <PageHeader
      title={greeting}
      subtitle={subtitle}
      actions={
        <>
          <Button can="pacientes" icon="users" onClick={() => navigate('pacientes', { nuevo: 1 })}>Registrar paciente</Button>
          <Button can="citas" variant="primary" icon="plus" onClick={() => navigate('citas', { nueva: 1 })}>Nueva cita</Button>
        </>
      }
    />
  )

  if (error) {
    return (
      <>
        {header}
        <Card>
          <ErrorState message={error} onRetry={reload} />
        </Card>
      </>
    )
  }

  const pending = nToday - view.todayAttended
  const longToday = capitalize(fmtDate(today, { weekday: 'long', day: 'numeric', month: 'long' }))

  // ----- agenda body: today → upcoming fallback → empty -----
  let agenda
  if (loading) {
    agenda = <ListSkeleton rows={4} />
  } else if (nToday > 0) {
    agenda = (
      <div className="list" role="list" aria-label="Citas de hoy">
        {view.todayCitas.map((c) => <AgendaItem key={c.idCita} cita={c} />)}
      </div>
    )
  } else if (view.upcoming.length > 0) {
    const n = view.upcoming.length
    agenda = (
      <>
        <div className="toolbar">
          <Icon name="calendar" size={16} className="faint" />
          <div>
            <div className="cell-main">Próximas citas</div>
            <div className="cell-sub">
              No hay citas para hoy. {n === 1 ? 'Esta es la siguiente en la agenda.' : `Estas son las ${n} siguientes en la agenda.`}
            </div>
          </div>
        </div>
        <div className="list" role="list" aria-label="Próximas citas">
          {view.upcoming.map((c) => <UpcomingItem key={c.idCita} cita={c} />)}
        </div>
      </>
    )
  } else {
    agenda = (
      <EmptyState
        icon="calendar"
        title="Agenda despejada"
        text="No hay citas para hoy ni próximas en la agenda. Programe una cita para empezar a organizar el día."
        action={<Button can="citas" variant="primary" icon="plus" onClick={() => navigate('citas', { nueva: 1 })}>Nueva cita</Button>}
      />
    )
  }

  // ----- specialty workload body -----
  let workload
  if (loading) {
    workload = <LoadSkeleton />
  } else if (view.load.length === 0) {
    workload = (
      <EmptyState
        icon="layers"
        title="Sin especialidades"
        text="Registre las especialidades médicas para ver cómo se distribuyen las citas."
        action={<Button size="sm" icon="plus" onClick={() => navigate('especialidades')}>Ir a especialidades</Button>}
      />
    )
  } else {
    const shown = view.load.slice(0, MAX_SPECIALTIES)
    const hidden = view.load.length - shown.length
    workload = (
      <>
        <div className="card-body stack" style={{ gap: 16 }}>
          {shown.map((e) => {
            const pct = view.maxLoad ? Math.max(4, Math.round((e.citas / view.maxLoad) * 100)) : 0
            return (
              <div key={e.idEspecialidad}>
                <div className="row-between" style={{ marginBottom: 8 }}>
                  <div className="row" style={{ gap: 8, minWidth: 0 }}>
                    <span className="cell-main">{e.nombre}</span>
                    <span className="cell-sub" style={{ whiteSpace: 'nowrap' }}>· {e.medicos ? plural(e.medicos, 'médico', 'médicos') : 'sin médicos'}</span>
                  </div>
                  <span className="num" style={{ whiteSpace: 'nowrap' }}>
                    <strong>{e.citas}</strong> <span className="muted">{e.citas === 1 ? 'cita' : 'citas'}</span>
                  </span>
                </div>
                <div className="bar" aria-hidden="true">
                  <span style={{ width: `${e.citas ? pct : 0}%` }} />
                </div>
              </div>
            )
          })}
        </div>
        {hidden > 0 && (
          <div className="card-foot">
            <LinkAction onClick={() => navigate('especialidades')}>
              Ver {plural(hidden, 'especialidad más', 'especialidades más')}
            </LinkAction>
          </div>
        )}
      </>
    )
  }

  // ----- recent consultations body -----
  let recent
  if (loading) {
    recent = <ListSkeleton rows={3} lead={false} />
  } else if (view.recent.length === 0) {
    recent = (
      <EmptyState
        icon="clipboard"
        title="Sin consultas registradas"
        text="Cuando se documente la atención de una cita, el diagnóstico aparecerá aquí."
        action={<Button size="sm" onClick={() => navigate('consultas')}>Ir a consultas</Button>}
      />
    )
  } else {
    recent = (
      <div className="list" role="list" aria-label="Consultas recientes">
        {view.recent.map((c) => (
          <div className="list-item" role="listitem" key={c.idConsulta}>
            <div style={{ flex: 1, minWidth: 0 }} title={c.diagnostico}>
              <Person person={c.paciente} sub={c.diagnostico || 'Sin diagnóstico'} />
            </div>
            <span className="cell-sub num" style={{ whiteSpace: 'nowrap' }}>{shortDate(c.fecha, today)}</span>
          </div>
        ))}
      </div>
    )
  }

  return (
    <>
      {header}

      <section className="grid grid-4" aria-label="Indicadores principales">
        <StatCard
          label="Citas de hoy"
          icon="calendar"
          tone="blue"
          loading={loading}
          value={nToday}
          foot={loading ? footSkeleton : nToday ? `${plural(view.todayAttended, 'atendida', 'atendidas')} · ${plural(pending, 'pendiente', 'pendientes')}` : 'Sin citas para hoy'}
        />
        <StatCard
          label="Próximos 7 días"
          icon="clock"
          tone="brand"
          loading={loading}
          value={view.nextWeek}
          foot={loading ? footSkeleton : `Hasta el ${fmtDate(view.weekEnd, { day: 'numeric', month: 'long' })}`}
        />
        <StatCard
          label="Pacientes registrados"
          icon="users"
          tone="green"
          loading={loading}
          value={view.totalPacientes}
          foot={loading ? footSkeleton : view.totalPacientes ? plural(view.activePatients, 'con cita activa', 'con citas activas') : 'Sin pacientes registrados'}
        />
        <StatCard
          label="Médicos registrados"
          icon="stethoscope"
          tone="violet"
          loading={loading}
          value={view.totalDoctores}
          foot={loading ? footSkeleton : view.totalDoctores ? `en ${plural(view.specialtiesInUse, 'especialidad', 'especialidades')}` : 'Sin médicos registrados'}
        />
      </section>

      <div className="grid grid-main">
        <Card title="Agenda de hoy" subtitle={longToday} action={<LinkAction onClick={() => navigate('citas')} label="Ver todas las citas">Ver todas</LinkAction>}>
          {agenda}
        </Card>

        <div className="stack" style={{ gap: 16 }}>
          <Card
            title="Carga por especialidad"
            subtitle="Citas asignadas según el área del médico"
            action={can('directorio') && <LinkAction onClick={() => navigate('especialidades')} label="Ver todas las especialidades">Ver todas</LinkAction>}
          >
            {workload}
          </Card>
          {can('consultas.ver') && (
            <Card
              title="Consultas recientes"
              subtitle="Últimos diagnósticos registrados"
              action={<LinkAction onClick={() => navigate('consultas')} label="Ver todas las consultas">Ver todas</LinkAction>}
            >
              {recent}
            </Card>
          )}
        </div>
      </div>
    </>
  )
}
