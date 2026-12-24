# Arquitectura

```
Navegador (React + Vite)
  │  correo, contraseña y segundo factor ──► Supabase Auth ──► token firmado (ES256)
  │  /api con el token
  ▼
API (ASP.NET Core, contenedor en Vercel)
  │  valida la firma con las llaves públicas de Supabase
  │  lee rol y estado en la tabla "usuario"
  │  entra como hospital_api, TLS con certificado verificado
  ▼
PostgreSQL (Supabase, session pooler)
```

- **Un solo dominio.** Vercel sirve el frontend y envía `/api` al contenedor (`vercel.json`), así que no hay CORS en producción.
- **El API es la única puerta a los datos.** La API REST automática de Supabase no tiene permisos sobre ninguna tabla, y además todas tienen RLS.
- **El token dice quién; la base dice qué puede hacer.** El rol no viaja en el token: se consulta en cada petición, por lo que un cambio surte efecto de inmediato.
- **Cerrado por defecto.** Un endpoint sin atributos exige cuenta activa; solo `/api/health` es público.
- **Auditoría en la base.** Los triggers anotan cada cambio aunque no pase por el API.

Backend: `Controllers` (rutas y roles) → `Services` (reglas y pertenencia) → `Data` (EF Core). Lo transversal está en `Common`. Contrato: [api-design.md](api-design.md). Operación: [OPERACION.md](OPERACION.md).
