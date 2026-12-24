# Imagen del API para producción (Vercel la construye con vercel.json).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Hospital_Database.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# El contenedor solo recibe tráfico del proxy de Vercel: se confía en X-Forwarded-*.
ENV Proxy__Confiar=true
# Sin privilegios de root (usuario "app" de la imagen oficial).
USER app
# Escucha en PORT si la plataforma lo define; si no, en el 8080.
# La contraseña de la base llega en ejecución por Supabase__DbPassword.
CMD ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet Hospital_Database.dll"]
