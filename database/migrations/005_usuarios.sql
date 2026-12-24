-- Cuentas con acceso a NOVAMED. La contraseña y el segundo factor los guarda
-- Supabase Auth; aquí vive lo que decide el permiso: rol, estado y, para un
-- médico, su ficha. El API consulta esta tabla en cada petición, así que un
-- cambio de rol o una desactivación surte efecto de inmediato.

create table usuario (
    id_usuario uuid primary key,          -- auth.users.id
    correo     varchar(100) not null,
    nombre     varchar(100) not null check (btrim(nombre) <> ''),
    rol        text not null check (rol in ('admin', 'recepcion', 'medico')),
    activo     boolean not null default true,
    id_doctor  integer unique references doctor (id_doctor),
    creado_en       timestamptz,
    creado_por      uuid,
    actualizado_en  timestamptz,
    actualizado_por uuid,
    -- Un médico siempre está enlazado a su ficha; los demás, nunca.
    constraint usuario_doctor_check check ((rol = 'medico') = (id_doctor is not null))
);

create unique index usuario_correo_key on usuario (lower(correo));

alter table usuario enable row level security;

create trigger sellar before insert or update on usuario
    for each row execute function sellar_cambio();
create trigger auditar after insert or update or delete on usuario
    for each row execute function registrar_auditoria('id_usuario');

-- Sin "delete": las cuentas se desactivan, no se borran, para que la auditoría
-- siempre pueda decir quién fue.
grant select, insert, update on usuario to hospital_api;
create policy api on usuario to hospital_api using (true) with check (true);
