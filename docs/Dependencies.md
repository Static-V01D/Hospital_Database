# Dependencies

## Backend (.NET C#)

To run the backend, ensure you have the following installed:

- [.NET SDK](https://dotnet.microsoft.com/download) 10.0 (see `Hospital_Database.csproj`)
- Restore NuGet packages by running `dotnet restore` in the `backend/` directory.

Key NuGet dependencies:
- `Npgsql.EntityFrameworkCore.PostgreSQL` (Entity Framework Core provider for PostgreSQL / Supabase)
- `Swashbuckle.AspNetCore` (Swagger API documentation)
- `Microsoft.AspNetCore.Authentication.JwtBearer` (validates Supabase Auth tokens)

Run the backend with `dotnet run` in `backend/`.

## Frontend (React/Vite)

To run the frontend, ensure you have the following installed:

- [Node.js](https://nodejs.org/) (version 22, the one CI uses)
- Run `npm install` in the `frontend/` directory to install dependencies from `package.json`.

Key npm dependencies (inferred from Vite and React setup):
- `react`
- `react-dom`
- `@supabase/auth-js` (sign-in and second factor)
- `@fontsource-variable/plus-jakarta-sans` (self-hosted font)
- `@vitejs/plugin-react`
- `vite`
- `eslint` (for linting, based on `eslint.config.js`)

Run the frontend with `npm run dev` in `frontend/`.

## Database

The database is PostgreSQL hosted on Supabase (project `Hospital_Database`); nothing needs to be installed locally.

- Schema: `database/migrations/` (001–005 already applied). New ones: `dotnet run --project tools/Mantenimiento -- migrar`.
- Test data: `database/seeds/seed.sql` (already loaded; run it only on empty tables).

The database password is never stored in the repository. The API signs in as the restricted role `hospital_api`; see [OPERACION.md](OPERACION.md). Set its password once per machine from `backend/`:

```bash
dotnet user-secrets set "Supabase:DbPassword" "<password>"
```

(or the environment variable `Supabase__DbPassword`). The non-secret part of the connection string (host, port, user) lives in `backend/appsettings.json`.

## Additional Setup

- Backend runs on http://localhost:5198, frontend on http://localhost:5173 (Vite proxies `/api` to the backend).
- To work on the UI with made-up data and no backend or account: `VITE_DEMO=true npm run dev`.
- Tests: `dotnet test backend.Tests`. They use the `test` schema of the configured database; set `ConnectionStrings__DefaultConnection` to use a local Postgres.
- `GET http://localhost:5198/api/health` confirms the API can reach the database.
- Refer to `README.md` and `README(React).md` for detailed setup instructions.