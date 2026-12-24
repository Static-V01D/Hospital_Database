-- Mínimo privilegio: el API entra como hospital_api, que solo lee y escribe
-- filas. No puede cambiar el esquema ni tocar la auditoría.
--
-- El rol se crea sin acceso. La contraseña la genera el dueño del proyecto con
--   dotnet run --project tools/Mantenimiento -- clave-api
-- y nunca pasa por el repositorio.

do $$
declare
    esquema text := current_schema();
    tabla   text;
    cuenta  text;
begin
    if not exists (select from pg_roles where rolname = 'hospital_api') then
        create role hospital_api nologin;
        alter role hospital_api set statement_timeout = '15s';
        alter role hospital_api set idle_in_transaction_session_timeout = '30s';
    end if;

    execute format('grant usage on schema %I to hospital_api', esquema);

    foreach tabla in array array['especialidad', 'doctor', 'paciente', 'cita', 'consulta'] loop
        execute format('grant select, insert, update, delete on %I to hospital_api', tabla);
        execute format('create policy api on %I to hospital_api using (true) with check (true)', tabla);
    end loop;

    -- Cuentas de la API REST automática de Supabase: además del RLS, sin
    -- permisos sobre las tablas de hoy ni sobre las futuras. (No existen en
    -- un Postgres normal, como el de CI.)
    foreach cuenta in array array['anon', 'authenticated', 'service_role'] loop
        if exists (select from pg_roles where rolname = cuenta) then
            execute format('revoke all on all tables in schema %I from %I', esquema, cuenta);
            execute format('revoke all on all sequences in schema %I from %I', esquema, cuenta);
            execute format('revoke all on all functions in schema %I from %I', esquema, cuenta);
            execute format('alter default privileges in schema %I revoke all on tables from %I', esquema, cuenta);
            execute format('alter default privileges in schema %I revoke all on sequences from %I', esquema, cuenta);
            execute format('alter default privileges in schema %I revoke all on functions from %I', esquema, cuenta);
        end if;
    end loop;
end $$;
