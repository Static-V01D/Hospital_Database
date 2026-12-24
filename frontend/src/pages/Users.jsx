// Usuarios — cuentas con acceso (solo administración): invitar, cambiar rol, desactivar y generar
// un enlace para crear una contraseña nueva. El enlace se muestra una vez; lo entrega el administrador.
import { useCallback, useMemo, useState } from 'react'
import { api, fullName } from '../api.js'
import { ROLE_LABEL } from '../auth.js'
import {
  Badge, Button, Card, DataTable, EmptyState, ErrorState, Field, FormModal, IconButton, Modal, PageHeader, byId, useData, useToast,
} from '../components/ui.jsx'

const KEYS = ['usuarios', 'doctores']
const EMPTY = { correo: '', nombre: '', rol: 'recepcion', idDoctor: '', activo: true }
const ROLE_HINT = {
  admin: 'Acceso total, incluidas las cuentas. Necesita verificación en dos pasos.',
  recepcion: 'Pacientes y citas. No ve diagnósticos.',
  medico: 'Sus citas, sus pacientes y las consultas que registra.',
}

export default function Users() {
  const toast = useToast()
  const { data, loading, error, reload } = useData(KEYS)
  const [form, setForm] = useState(null)
  const [link, setLink] = useState(null) // { nombre, url }
  const doctors = useMemo(() => byId(data.doctores, 'idDoctor'), [data.doctores])
  const users = data.usuarios ?? []
  const close = useCallback(() => setForm(null), [])
  const set = (name) => (e) => setForm((f) => ({ ...f, [name]: e.target.type === 'checkbox' ? e.target.checked : e.target.value }))

  // Fichas libres, más la que ya tiene esta cuenta.
  const taken = new Set(users.filter((u) => u.idUsuario !== form?.idUsuario).map((u) => u.idDoctor))
  const freeDoctors = (data.doctores ?? []).filter((d) => !taken.has(d.idDoctor))

  const submit = async () => {
    const body = {
      nombre: form.nombre,
      rol: form.rol,
      idDoctor: form.rol === 'medico' ? Number(form.idDoctor) || null : null,
    }
    if (form.idUsuario) {
      await api.update('usuarios', form.idUsuario, { ...body, activo: form.activo })
      toast('Cuenta actualizada')
    } else {
      const created = await api.create('usuarios', { ...body, correo: form.correo })
      setLink({ nombre: created.usuario.nombre, url: created.enlace })
    }
    close()
    reload()
  }

  const newLink = async (u) => {
    try {
      setLink({ nombre: u.nombre, url: (await api.userLink(u.idUsuario)).enlace })
    } catch (e) {
      toast(e.message, 'error')
    }
  }
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(link.url)
      toast('Enlace copiado')
    } catch {
      toast('No se pudo copiar. Seleccione el enlace y cópielo a mano.', 'error')
    }
  }

  const invite = <Button variant="primary" icon="plus" onClick={() => setForm(EMPTY)}>Invitar persona</Button>
  const columns = [
    { key: 'nombre', header: 'Persona', render: (u) => <><div className="cell-main">{u.nombre}</div><div className="cell-sub">{u.correo}</div></> },
    { key: 'rol', header: 'Rol', render: (u) => <>{ROLE_LABEL[u.rol]}{u.idDoctor && <div className="cell-sub">{fullName(doctors[u.idDoctor])}</div>}</> },
    { key: 'activo', header: 'Estado', render: (u) => <Badge tone={u.activo ? 'green' : ''} dot>{u.activo ? 'Activa' : 'Desactivada'}</Badge> },
  ]

  return (
    <>
      <PageHeader title="Usuarios" subtitle="Personas que pueden entrar a NOVAMED y lo que puede hacer cada una." actions={invite} />
      <Card>
        {error ? <ErrorState message={error} onRetry={reload} /> : (
          <DataTable
            columns={columns}
            rows={users}
            rowKey="idUsuario"
            loading={loading && !data.usuarios}
            empty={<EmptyState icon="users" title="Aún no hay cuentas" action={invite} />}
            actions={(u) => (
              <>
                {u.activo && <IconButton icon="lock" label="Generar enlace para una contraseña nueva" onClick={() => newLink(u)} />}
                <IconButton icon="edit" label="Editar cuenta" onClick={() => setForm({ ...u, idDoctor: u.idDoctor ?? '' })} />
              </>
            )}
          />
        )}
      </Card>

      <FormModal
        open={Boolean(form)}
        onClose={close}
        title={form?.idUsuario ? 'Editar cuenta' : 'Invitar persona'}
        subtitle={form?.idUsuario ? form.correo : 'Recibirá un enlace para crear su contraseña.'}
        submitLabel={form?.idUsuario ? 'Guardar cambios' : 'Crear invitación'}
        onSubmit={submit}
      >
        {form && (
          <>
            <Field label="Nombre completo" required>
              <input className="input" required maxLength={100} value={form.nombre} onChange={set('nombre')} />
            </Field>
            {!form.idUsuario && (
              <Field label="Correo electrónico" required>
                <input className="input" type="email" required maxLength={100} value={form.correo} onChange={set('correo')} />
              </Field>
            )}
            <Field label="Rol" required hint={ROLE_HINT[form.rol]}>
              <select className="select" value={form.rol} onChange={set('rol')}>
                {Object.entries(ROLE_LABEL).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
              </select>
            </Field>
            {form.rol === 'medico' && (
              <Field label="Ficha del médico" required hint="Verá las citas de este médico.">
                <select className="select" required value={form.idDoctor} onChange={set('idDoctor')}>
                  <option value="">Seleccione un médico</option>
                  {freeDoctors.map((d) => <option key={d.idDoctor} value={d.idDoctor}>{fullName(d)}</option>)}
                </select>
              </Field>
            )}
            {form.idUsuario && (
              <label className="check">
                <input type="checkbox" checked={form.activo} onChange={set('activo')} />
                <span>Cuenta activa. Al desactivarla pierde el acceso de inmediato.</span>
              </label>
            )}
          </>
        )}
      </FormModal>

      <Modal
        open={Boolean(link)}
        onClose={() => setLink(null)}
        title={`Enlace para ${link?.nombre}`}
        footer={<><Button variant="ghost" onClick={() => setLink(null)}>Cerrar</Button><Button variant="primary" onClick={copy}>Copiar enlace</Button></>}
      >
        <p className="muted" style={{ marginBottom: 14 }}>
          Envíelo solo a esta persona, por un medio privado: quien lo abra podrá poner la contraseña de la cuenta.
          Sirve una sola vez y no volverá a mostrarse.
        </p>
        <input className="input" readOnly aria-label="Enlace de acceso" value={link?.url ?? ''} onFocus={(e) => e.target.select()} />
      </Modal>
    </>
  )
}
