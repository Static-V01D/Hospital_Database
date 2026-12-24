# API de NOVAMED — contrato

Base: `/api`. JSON en camelCase. En desarrollo, Swagger está en `http://localhost:5198/swagger`.

## Sesión y permisos

Todo exige `Authorization: Bearer <token de Supabase Auth>`, salvo `/api/health`. El rol sale de la tabla `usuario`, no del token.

| | `admin` | `recepcion` | `medico` |
|---|---|---|---|
| Pacientes, Citas | todo | todo | leer los suyos |
| Consultas | todo | — | leer, crear y editar las de sus citas |
| Doctores, Especialidades | todo | leer | leer |
| Panel | completo | sin `consultasRecientes` | solo su agenda |
| Usuarios | todo | — | — |

- Un médico recibe 404 al pedir un registro ajeno, igual que si no existiera.
- Un administrador necesita una sesión con segundo factor (`aal2`).
- `GET /api/Yo` devuelve `nombre`, `rol` y `estado` (`activa`, `sin_acceso` o `falta_segundo_factor`). Solo pide un token válido.

### Usuarios

| Operación | Cuerpo | Respuesta |
|---|---|---|
| `GET /api/Usuarios` | | 200 con un arreglo |
| `POST /api/Usuarios` | `correo`*, `nombre`*, `rol`*, `idDoctor` (solo médico) | 201 con `usuario` y `enlace` |
| `PUT /api/Usuarios/{id}` | `nombre`*, `rol`*, `activo`*, `idDoctor` | 204 |
| `POST /api/Usuarios/{id}/enlace` | | 200 con `enlace` para una contraseña nueva |

## Recursos

Los cinco recursos tienen las mismas operaciones:

| Operación | Respuesta correcta |
|---|---|
| `GET /api/{Recurso}` | 200 con un arreglo |
| `GET /api/{Recurso}/{id}` | 200 con el objeto |
| `POST /api/{Recurso}` | 201 con el objeto creado y la cabecera `Location` |
| `PUT /api/{Recurso}/{id}` | 204 sin cuerpo |
| `DELETE /api/{Recurso}/{id}` | 204 sin cuerpo |

El id siempre es el de la ruta. Los ids u objetos anidados que vengan en el cuerpo se ignoran.

| Recurso | Campos que acepta (`*` obligatorio) |
|---|---|
| `Especialidades` | `nombre`* (100) |
| `Doctores` | `nombre`* (50), `apellido`* (50), `idEspecialidad`* |
| `Pacientes` | `nombre`* (50), `apellido`* (50), `fechaNacimiento`, `telefono` (20), `email` (100) |
| `Citas` | `idPaciente`*, `idDoctor`*, `fecha`*, `hora`*, `motivo`* (500) |
| `Consultas` | `idCita`*, `diagnostico`* (500), `observaciones`* (4000) |

- Entre paréntesis, la longitud máxima. Los espacios sobrantes se eliminan.
- `fecha` y `fechaNacimiento` se envían como `YYYY-MM-DD` y se devuelven como `YYYY-MM-DDT00:00:00`.
- `hora` es `HH:MM:SS`, con los segundos en cero, desde las 06:00 y antes de las 22:00.
- `Doctores` devuelve además `especialidad`; `Citas`, `paciente`, `doctor` y `atendida` (ya tiene consulta).
- El API acepta pacientes sin teléfono ni correo. El formulario web sí los exige.

## Filtros y paginación

| Recurso | Filtros |
|---|---|
| `Citas` | `desde`, `hasta` (inclusive), `idDoctor`, `idPaciente` |
| `Doctores` | `idEspecialidad` |
| `Pacientes` | `buscar` (nombre, correo o teléfono) |

Todos los listados aceptan `pagina` (desde 1) y `tamano` (1 a 200; 50 si solo se indica `pagina`). El cuerpo sigue siendo un arreglo y el total viaja en la cabecera `X-Total-Count`. Sin esos parámetros se devuelve la lista completa.

## Panel

`GET /api/Panel/resumen?hoy=YYYY-MM-DD` devuelve en una respuesta todo lo que muestra el Panel general: `citasHoy`, `proximas` (solo si hoy no hay citas), `citasProximos7Dias`, `totalPacientes`, `pacientesConCitaActiva`, `totalDoctores`, `especialidadesEnUso`, `cargaPorEspecialidad` y `consultasRecientes`. Sin `hoy` se usa la fecha de la clínica (`Clinica:ZonaHoraria`).

## Reglas de negocio

- Ni un médico ni un paciente pueden tener dos citas en la misma fecha y hora.
- Una consulta por cita, y solo de citas de hoy o anteriores. Una cita con consulta no puede moverse al futuro.
- No se borran registros con dependientes: especialidad con médicos, médico o paciente con citas, cita con consulta.
- No hay dos especialidades con el mismo nombre, sin distinguir mayúsculas ni acentos.

## Errores

Siempre `application/problem+json`, en español y sin trazas:

```json
{ "title": "Conflicto", "status": 409, "detail": "El médico ya tiene una cita en esa fecha y hora." }
```

| Código | Cuándo |
|---|---|
| 400 | Datos inválidos o referencia a un registro inexistente. Los de validación incluyen `errors`, con los mensajes por campo |
| 401 | Falta el token, venció o no es válido |
| 403 | La cuenta no tiene permiso, está desactivada o le falta el segundo factor |
| 404 | El registro de la ruta no existe |
| 409 | Choca con los datos actuales (reglas de negocio) |
| 413 | Cuerpo de más de 64 KB |
| 429 | Demasiadas peticiones (300 por minuto y dirección; 60 de escritura) |
| 503 | La base de datos o el servicio de cuentas no responde |
| 500 | Error inesperado; el detalle queda solo en el log del servidor |

`detail` es el texto para mostrar al usuario.

## Estado

`GET /api/health` responde 200 si la base de datos contesta y un error si no.
