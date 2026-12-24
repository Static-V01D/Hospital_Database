-- Reglas que hasta ahora solo comprobaba la aplicación. Dos peticiones
-- simultáneas podían saltárselas; la base de datos ya no lo permite.

alter table cita
    add constraint cita_doctor_horario_key   unique (id_doctor, fecha, hora),
    add constraint cita_paciente_horario_key unique (id_paciente, fecha, hora),
    -- Horario de la clínica. Si cambia, cambiar también HorarioClinica en
    -- backend/Common/Utilidades.cs.
    add constraint cita_hora_check check (hora >= '06:00' and hora < '22:00');

-- Las restricciones únicas ya indexan estas columnas.
drop index cita_id_doctor_idx;
drop index cita_id_paciente_idx;

alter table especialidad add constraint especialidad_nombre_check check (btrim(nombre) <> '');
create unique index especialidad_nombre_key on especialidad (lower(nombre));

alter table doctor
    add constraint doctor_nombre_check check (btrim(nombre) <> '' and btrim(apellido) <> '');

alter table paciente
    add constraint paciente_nombre_check check (btrim(nombre) <> '' and btrim(apellido) <> '');
