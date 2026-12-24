// Demo store: made-up data kept in memory, to work on the UI without a backend or an account.
// Only with `VITE_DEMO=true npm run dev`. api.js loads this file behind import.meta.env.DEV,
// so a production build never contains it.
import { RESOURCES, dateOnly } from './api.js'

// ---------- demo data ----------
// Built from local date parts (not toISOString, which is UTC) so "today" matches todayISO().
const day = (offset) => {
  const d = new Date()
  d.setDate(d.getDate() + offset)
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}T00:00:00`
}
const demo = {
  especialidades: [
    { idEspecialidad: 1, nombre: 'Cardiología' },
    { idEspecialidad: 2, nombre: 'Pediatría' },
    { idEspecialidad: 3, nombre: 'Neurología' },
    { idEspecialidad: 4, nombre: 'Medicina Interna' },
  ],
  doctores: [
    { idDoctor: 1, nombre: 'Carlos', apellido: 'Rodríguez', idEspecialidad: 1 },
    { idDoctor: 2, nombre: 'María', apellido: 'Santos', idEspecialidad: 2 },
    { idDoctor: 3, nombre: 'Elena', apellido: 'Vázquez', idEspecialidad: 3 },
    { idDoctor: 4, nombre: 'Javier', apellido: 'Morales', idEspecialidad: 4 },
  ],
  pacientes: [
    { idPaciente: 1, nombre: 'Luis', apellido: 'Pérez', fechaNacimiento: '1986-03-14T00:00:00', telefono: '7875551234', email: 'luis@email.com' },
    { idPaciente: 2, nombre: 'Ana', apellido: 'López', fechaNacimiento: '1992-11-02T00:00:00', telefono: '7874442222', email: 'ana@email.com' },
    { idPaciente: 3, nombre: 'Sofía', apellido: 'Rivera', fechaNacimiento: '2015-06-21T00:00:00', telefono: '7873339876', email: 'sofia.r@email.com' },
    { idPaciente: 4, nombre: 'Miguel', apellido: 'Torres', fechaNacimiento: '1958-01-30T00:00:00', telefono: '7872227788', email: 'mtorres@email.com' },
    { idPaciente: 5, nombre: 'Gabriela', apellido: 'Ortiz', fechaNacimiento: '1979-09-09T00:00:00', telefono: '7871114455', email: 'gortiz@email.com' },
  ],
  citas: [
    { idCita: 1, idPaciente: 1, idDoctor: 1, fecha: day(-6), hora: '10:00:00', motivo: 'Chequeo general' },
    { idCita: 2, idPaciente: 2, idDoctor: 2, fecha: day(-3), hora: '11:30:00', motivo: 'Consulta pediátrica' },
    { idCita: 3, idPaciente: 4, idDoctor: 1, fecha: day(0), hora: '08:30:00', motivo: 'Dolor torácico leve' },
    { idCita: 4, idPaciente: 3, idDoctor: 2, fecha: day(0), hora: '13:15:00', motivo: 'Vacunación' },
    { idCita: 5, idPaciente: 5, idDoctor: 3, fecha: day(1), hora: '09:45:00', motivo: 'Migrañas recurrentes' },
    { idCita: 6, idPaciente: 1, idDoctor: 4, fecha: day(3), hora: '15:00:00', motivo: 'Seguimiento de laboratorio' },
  ],
  usuarios: [],
  consultas: [
    { idConsulta: 1, idCita: 1, diagnostico: 'Paciente saludable', observaciones: 'Repetir chequeo en 12 meses' },
    { idConsulta: 2, idCita: 2, diagnostico: 'Infección respiratoria leve', observaciones: 'Reposo e hidratación' },
  ],
}

export async function demoCall(key, method, id, body) {
  const { id: idField } = RESOURCES[key]
  const list = demo[key]
  await new Promise((r) => setTimeout(r, 120))
  if (method === 'GET') {
    const attended = new Set(demo.consultas.map((c) => c.idCita))
    return structuredClone(key === 'citas' ? list.map((c) => ({ ...c, atendida: attended.has(c.idCita) })) : list)
  }
  if (method === 'POST') {
    const item = { ...body, [idField]: Math.max(0, ...list.map((x) => x[idField])) + 1 }
    list.push(item)
    return item
  }
  const idx = list.findIndex((x) => x[idField] === id)
  if (method === 'PUT' && idx >= 0) list[idx] = { ...body, [idField]: id }
  if (method === 'DELETE' && idx >= 0) list.splice(idx, 1)
  return null
}

// Same shape as GET /api/Panel/resumen, computed from the demo store.
export async function demoPanel(hoy) {
  await new Promise((r) => setTimeout(r, 120))
  const { citas, pacientes, doctores, especialidades, consultas } = demo
  const [y, m, d] = hoy.split('-').map(Number)
  const end = new Date(y, m - 1, d + 7)
  const finSemana = `${end.getFullYear()}-${String(end.getMonth() + 1).padStart(2, '0')}-${String(end.getDate()).padStart(2, '0')}`
  const attended = new Set(consultas.map((c) => c.idCita))
  const patient = (id) => pacientes.find((p) => p.idPaciente === id)
  const doctor = (id) => doctores.find((x) => x.idDoctor === id)
  const key = (c) => `${dateOnly(c.fecha)}T${c.hora}`
  const sorted = [...citas].sort((p, q) => key(p).localeCompare(key(q)))
  const decorate = (c) => ({ ...c, atendida: attended.has(c.idCita), paciente: patient(c.idPaciente), medico: doctor(c.idDoctor) })
  const citasHoy = sorted.filter((c) => dateOnly(c.fecha) === hoy).map(decorate)
  const future = sorted.filter((c) => dateOnly(c.fecha) > hoy)
  return structuredClone({
    hoy,
    finSemana,
    citasHoy,
    proximas: citasHoy.length ? [] : future.slice(0, 5).map(decorate),
    citasProximos7Dias: future.filter((c) => dateOnly(c.fecha) <= finSemana).length,
    totalPacientes: pacientes.length,
    pacientesConCitaActiva: new Set(citas.filter((c) => dateOnly(c.fecha) >= hoy && !attended.has(c.idCita)).map((c) => c.idPaciente)).size,
    totalDoctores: doctores.length,
    especialidadesEnUso: new Set(doctores.map((x) => x.idEspecialidad)).size,
    cargaPorEspecialidad: especialidades
      .map((e) => ({
        ...e,
        citas: citas.filter((c) => doctor(c.idDoctor)?.idEspecialidad === e.idEspecialidad).length,
        medicos: doctores.filter((x) => x.idEspecialidad === e.idEspecialidad).length,
      }))
      .sort((p, q) => q.citas - p.citas || p.nombre.localeCompare(q.nombre, 'es')),
    consultasRecientes: [...consultas]
      .sort((p, q) => q.idConsulta - p.idConsulta)
      .slice(0, 4)
      .map((c) => {
        const cita = citas.find((x) => x.idCita === c.idCita)
        return { ...c, fecha: cita?.fecha, paciente: patient(cita?.idPaciente) }
      }),
  })
}
