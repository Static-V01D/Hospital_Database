# Operación de NOVAMED

Todos los comandos se ejecutan desde la raíz del repositorio. Ninguna contraseña se guarda en el repositorio, que es público.

## Dónde vive cada secreto

| Nombre | Para qué | Dónde |
|---|---|---|
| `Supabase__DbPassword` | Contraseña de `hospital_api`, el rol con el que entra el API | Vercel (Sensitive) y user-secrets |
| `Supabase__SecretKey` | Llave secreta de Supabase; crea cuentas y enlaces de acceso | Solo Vercel (Sensitive) |
| `Supabase:AdminPassword` | Contraseña de `postgres`; migraciones y respaldos | Solo user-secrets de tu equipo |

Variables no secretas en Vercel: `PORT=8080` y, solo durante la transición, `Supabase__DbUser=postgres`.

## Puesta en marcha (una vez)

1. **Cerrar el registro público.** Supabase → Authentication → Sign In / Providers → desactivar "Allow new users to sign up". En la política de contraseñas, mínimo 12 caracteres.
   En Authentication → URL Configuration, poner `https://novamed-jet.vercel.app` como Site URL. Es la dirección a la que llevan los correos que se envían desde el panel; de fábrica apunta a `http://localhost:3000`.
2. **Primera cuenta.** Supabase → Authentication → Users → Add user → Create new user, con "Auto Confirm User".
3. **Contraseña de `postgres`** en tu equipo (se obtiene o cambia en Supabase → Database → Settings):

   ```powershell
   dotnet user-secrets set "Supabase:AdminPassword" "<contraseña>" --project backend
   ```

4. **Darle acceso de administrador** a la primera cuenta:

   ```powershell
   dotnet run --project tools/Mantenimiento -- crear-admin correo@ejemplo.com "Nombre Apellido"
   ```

   Al entrar por primera vez, NOVAMED pide configurar el segundo factor con el teléfono.
5. **Pasar el API al rol restringido.** El siguiente comando genera la contraseña de `hospital_api` y la copia al portapapeles:

   ```powershell
   dotnet run --project tools/Mantenimiento -- clave-api
   ```

   En Vercel → Settings → Environment Variables: pegarla en `Supabase__DbPassword`, borrar `Supabase__DbUser` y volver a desplegar. Los tres pasos van juntos: a medias, el API no puede entrar a la base.
6. **Gestión de cuentas.** Supabase → Settings → API Keys → crear una llave secreta y guardarla en Vercel como `Supabase__SecretKey` (Sensitive, Production). Sin ella todo funciona menos invitar personas y generar enlaces.

## Cuentas

La página Usuarios (solo administración) crea la cuenta y muestra un enlace de un solo uso. Envíelo por un medio privado: quien lo abra pone la contraseña. No se envían correos.

- **Olvidó la contraseña:** Usuarios → icono del candado → enviar el enlace nuevo.
- **La olvidó el único administrador:** Supabase → Authentication → Users → la cuenta → Send password recovery. Requiere el Site URL del paso 1.
- **Se fue de la clínica:** Usuarios → editar → desmarcar "Cuenta activa". Pierde el acceso en la siguiente petición. Las cuentas no se borran para que la auditoría conserve quién fue.
- **Un administrador perdió el teléfono:** Supabase → Authentication → Users → la cuenta → eliminar su factor. Al entrar configurará uno nuevo.

Conviene tener dos administradores: nadie puede quitarse el acceso a sí mismo, pero sí perder el teléfono.

## Migraciones

Una migración es un archivo numerado en `database/migrations/`. Una vez aplicada no se edita: el migrador compara su huella y se detiene si cambió.

```powershell
dotnet run --project tools/Mantenimiento -- migrar
```

Aplicarla antes de publicar el código que la necesita. Las pruebas crean su base desde estos mismos archivos.

## Respaldos

```powershell
dotnet run --project tools/Mantenimiento -- respaldo
```

Guarda un `.zip` en `Documentos\NOVAMED-respaldos` y comprueba que se puede restaurar. El archivo contiene datos de pacientes sin cifrar: guárdelo en un disco cifrado. No incluye las contraseñas ni los segundos factores, que viven en Supabase Auth.

Para restaurar sobre una base con las migraciones aplicadas y las tablas vacías:

```powershell
dotnet run --project tools/Mantenimiento -- restaurar <archivo.zip>
```

## Publicar y volver atrás

Cada push a `main` despliega en Vercel aunque CI falle; conviene correr `dotnet test backend.Tests` antes. Para volver a la versión anterior: Vercel → Deployments → la anterior → Instant Rollback. Eso no deshace migraciones.

`GET /api/health` responde 200 si el API llega a la base.

## Consultar la auditoría

En el SQL Editor de Supabase (el API no puede leerla):

```sql
select a.ocurrido_en, u.nombre, a.operacion, a.tabla, a.id_registro, a.antes, a.despues
from auditoria a left join usuario u using (id_usuario)
order by a.ocurrido_en desc limit 100;
```

Un usuario vacío significa que el cambio se hizo fuera de NOVAMED. La auditoría guarda cambios, no lecturas.

## Si se filtra un secreto

| Secreto | Qué hacer |
|---|---|
| `hospital_api` | Repetir el paso 5 (`clave-api`, Vercel, desplegar) |
| `postgres` | Supabase → Database → Settings → Reset password; actualizar user-secrets |
| Llave secreta | Supabase → Settings → API Keys → revocar, crear otra y cambiarla en Vercel |
| Cuenta de una persona | Desactivarla en Usuarios |
