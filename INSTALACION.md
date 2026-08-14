# Guía de instalación y configuración — ecommerce-b2c (Meraki Shop)

Esta guía cubre todo lo necesario para levantar el sistema desde cero en una máquina nueva: qué
instalar, cómo configurarlo, y cómo ponerlo a correr tanto en desarrollo como en producción.

> **Sobre un "instalador"**: este sistema es una aplicación web (ASP.NET Core + PostgreSQL), no un
> programa de escritorio — no existe (ni tendría sentido) un `.exe` tipo "Siguiente > Siguiente >
> Finalizar" que lo instale todo, porque además del código hace falta una base de datos corriendo,
> credenciales de servicios externos (correo, pagos) y, en producción, un servidor donde alojarlo.
> Lo que sí se puede — y es lo que hace esta guía — es dejar cada paso tan detallado que instalarlo
> sea mecánico, sin necesitar decisiones a mitad de camino.

## Índice

1. [Requisitos previos](#1-requisitos-previos)
2. [Obtener el código](#2-obtener-el-código)
3. [Configurar PostgreSQL](#3-configurar-postgresql)
4. [Configurar la cadena de conexión](#4-configurar-la-cadena-de-conexión)
5. [Aplicar las migraciones (crear las tablas)](#5-aplicar-las-migraciones-crear-las-tablas)
6. [Ejecutar en desarrollo](#6-ejecutar-en-desarrollo)
7. [Cuenta de administrador](#7-cuenta-de-administrador)
8. [Configurar el correo (notificaciones)](#8-configurar-el-correo-notificaciones)
9. [Configurar Wompi (pagos reales)](#9-configurar-wompi-pagos-reales)
10. [Configurar el selector de imágenes de Google (opcional)](#10-configurar-el-selector-de-imágenes-de-google-opcional)
11. [Publicar para producción](#11-publicar-para-producción)
12. [Checklist antes de salir en vivo](#12-checklist-antes-de-salir-en-vivo)
13. [Solución de problemas comunes](#13-solución-de-problemas-comunes)

---

## 1. Requisitos previos

Instalar, en este orden:

| Software | Versión | Dónde conseguirlo |
|---|---|---|
| **.NET SDK** | 10.0 o superior | https://dotnet.microsoft.com/download |
| **PostgreSQL** | 14 o superior | https://www.postgresql.org/download/ |
| **Git** | cualquiera reciente | https://git-scm.com/downloads |

Verificar que quedaron bien instalados:

```bash
dotnet --version
# debe mostrar 10.x.x

psql --version
# si el comando no se reconoce en Windows, psql sí está instalado pero no en el PATH —
# se puede llamar por la ruta completa, normalmente:
# "C:\Program Files\PostgreSQL\<version>\bin\psql.exe"
```

El instalador de PostgreSQL para Windows trae además **pgAdmin 4**, una interfaz gráfica para
administrar la base de datos sin usar la terminal — cómoda si no se quiere usar `psql` a mano.

No se necesita instalar IIS, Apache, ni ningún servidor web aparte para desarrollo — ASP.NET Core
trae su propio servidor (Kestrel) y corre standalone con `dotnet run`.

> ⚠️ Aunque el proyecto viva dentro de una carpeta que Apache podría servir, **Apache no ejecuta
> aplicaciones ASP.NET Core**. Ignorar cualquier configuración de Apache para esta carpeta.

---

## 2. Obtener el código

```bash
git clone <url-del-repositorio> ecommerce-b2c
cd ecommerce-b2c
dotnet restore
```

`dotnet restore` descarga todas las dependencias (paquetes NuGet) que usa el proyecto — EF Core,
Npgsql, MailKit, QuestPDF, etc. Es automático, no requiere configuración.

---

## 3. Configurar PostgreSQL

Hay que crear una base de datos y un usuario propio para la aplicación (no usar el superusuario
`postgres` para esto).

**Opción A — con `psql`:**

```sql
-- Conectarse como el superusuario que quedó configurado al instalar PostgreSQL:
psql -U postgres

-- Dentro de psql:
CREATE DATABASE ecommerceb2c;
CREATE USER ecommerce_app WITH PASSWORD 'elige-una-contraseña-segura';
GRANT ALL PRIVILEGES ON DATABASE ecommerceb2c TO ecommerce_app;
\c ecommerceb2c
GRANT ALL ON SCHEMA public TO ecommerce_app;
```

**Opción B — con pgAdmin 4** (interfaz gráfica):

1. Abrir pgAdmin 4, conectarse al servidor local.
2. Clic derecho en **Databases** → **Create** → **Database…** → nombre `ecommerceb2c`.
3. Clic derecho en **Login/Group Roles** → **Create** → **Login/Group Role…** → nombre
   `ecommerce_app`, pestaña **Definition** con la contraseña, pestaña **Privileges** con
   **Can login?** activado.
4. Volver a la base `ecommerceb2c` → **Properties** → pestaña **Security** → agregar `ecommerce_app`
   con privilegio `ALL`.

Guardar en un lugar seguro: **host** (`localhost` o `127.0.0.1`), **puerto** (`5432` por defecto),
**nombre de la base** (`ecommerceb2c`), **usuario** (`ecommerce_app`) y **contraseña** — se usan en
el siguiente paso.

---

## 4. Configurar la cadena de conexión

La cadena de conexión **nunca va en `appsettings.json`** (ese archivo sí se sube al repositorio) —
se guarda aparte con la herramienta `user-secrets` de .NET, que la deja en un archivo fuera del
proyecto, en el perfil del usuario de Windows.

```bash
cd src/ECommerce.Web
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=127.0.0.1;Port=5432;Database=ecommerceb2c;Username=ecommerce_app;Password=<la-contraseña-del-paso-3>"
```

Para confirmar qué quedó guardado (sin exponer la contraseña completa en pantallas compartidas):

```bash
dotnet user-secrets list
```

---

## 5. Aplicar las migraciones (crear las tablas)

Las "migraciones" son el historial de cambios de la estructura de la base de datos — no hay que
crear las tablas a mano, EF Core las genera.

**No hace falta ningún paso manual**: la aplicación aplica las migraciones pendientes solas cada vez
que arranca (`Database.MigrateAsync()` en `Program.cs`). Basta con seguir al paso 6.

Si en algún momento se necesita aplicarlas manualmente (por ejemplo, antes de desplegar en un
servidor donde no se quiere dar permiso de arranque automático), instalar la herramienta de EF Core
una sola vez y correr:

```bash
dotnet tool install --global dotnet-ef
dotnet ef database update --project src/ECommerce.Infrastructure --startup-project src/ECommerce.Web
```

---

## 6. Ejecutar en desarrollo

Desde la raíz del repositorio:

```bash
dotnet build
dotnet run --project src/ECommerce.Web
```

La consola muestra la URL donde quedó escuchando (normalmente `http://localhost:5259`). Al arrancar
por primera vez:

1. Aplica las migraciones automáticamente (crea todas las tablas).
2. Si el catálogo está vacío, lo llena con los datos de ejemplo definidos en
   `DataSeeder.cs` (categorías, marcas y productos de Meraki Shop).
3. Crea el rol **Admin** y la cuenta de administrador de arranque (ver siguiente sección).

Para detener el servidor: `Ctrl+C` en la terminal donde está corriendo.

---

## 7. Cuenta de administrador

El sistema crea automáticamente una cuenta admin de arranque si no existe ninguna:

- **Email**: `admin@ecommerce.local`
- **Contraseña**: `Admin123!`

Con esta cuenta se entra al panel desde **Panel Admin** en el menú superior (o directamente en
`/Admin/Productos`).

> ⚠️ **Es una cuenta de arranque para poder empezar a configurar la tienda — no una credencial para
> producción.** Antes de operar con clientes reales: entrar con esta cuenta y cambiar la contraseña
> desde el propio sitio, o crear una cuenta admin nueva y luego eliminar/deshabilitar esta.

---

## 8. Configurar el correo (notificaciones)

El sistema manda correos automáticos en 5 momentos: confirmación de compra, cambios de estado del
pedido, cancelación, solicitud de derecho de retracto y su resolución.

**Mientras no se configure nada, el sistema sigue funcionando normal** — simplemente no manda
correos (queda un aviso en el log, "correo no configurado, se omite el envío"). No es un requisito
para que la tienda opere, pero sí para que el cliente reciba avisos.

### Opción recomendada para pruebas: Mailtrap

Atrapa los correos en una bandeja de pruebas — no le llegan a nadie real. Plan gratuito.

1. Crear cuenta en https://mailtrap.io/ → **Email Testing** → copiar host, puerto, usuario y
   contraseña del inbox de pruebas.
2. Configurar:
   ```bash
   cd src/ECommerce.Web
   dotnet user-secrets set "Correo:SmtpHost" "sandbox.smtp.mailtrap.io"
   dotnet user-secrets set "Correo:SmtpPort" "587"
   dotnet user-secrets set "Correo:Usuario" "<usuario-de-mailtrap>"
   dotnet user-secrets set "Correo:Password" "<password-de-mailtrap>"
   dotnet user-secrets set "Correo:RemitenteEmail" "no-responder@merakishop.local"
   ```

### Para correos reales: Gmail con contraseña de aplicación

Requiere una cuenta de Gmail con verificación en 2 pasos activada.

1. Activar verificación en 2 pasos: https://myaccount.google.com/security
2. Generar una contraseña de aplicación: https://myaccount.google.com/apppasswords (**no** es la
   contraseña normal de la cuenta — Google la rechaza si se usa esa).
3. Configurar:
   ```bash
   dotnet user-secrets set "Correo:SmtpHost" "smtp.gmail.com"
   dotnet user-secrets set "Correo:SmtpPort" "587"
   dotnet user-secrets set "Correo:Usuario" "tu-correo@gmail.com"
   dotnet user-secrets set "Correo:Password" "<contraseña-de-aplicación-de-16-caracteres>"
   dotnet user-secrets set "Correo:RemitenteEmail" "tu-correo@gmail.com"
   ```

> ⚠️ La contraseña de aplicación tiene que generarse con la **misma cuenta de Google** que se pone
> en `Correo:Usuario` — si se generó con una cuenta y se configura otra distinta, la autenticación
> falla (`535: Username and Password not accepted`) aunque los datos "se vean bien".

El nombre del remitente (`Correo:RemitenteNombre`, hoy "Meraki Shop") ya está en `appsettings.json`
porque no es información sensible — solo `Usuario`, `Password` y `SmtpHost` van por `user-secrets`.

---

## 9. Configurar Wompi (pagos reales)

El checkout redirige a **Wompi** para procesar el pago real (tarjeta, PSE, Nequi, etc.). Sin estas
llaves configuradas, el botón de pago sigue funcionando pero Wompi va a rechazar la transacción por
no reconocer las credenciales.

### 9.1. Crear la cuenta de comercio

1. Registrarse en https://comercios.wompi.co/ (gratis).
2. **Importante**: el registro pide **RUT** (Registro Único Tributario) para crear la cuenta de
   comerciante, incluso para el ambiente de pruebas (sandbox). Si la tienda todavía no tiene RUT,
   este paso queda bloqueado hasta tramitarlo — no hay forma de saltarlo ni llaves de sandbox
   públicas/genéricas para usar mientras tanto.
3. Una vez dentro del panel de Wompi, ir a la sección de **Desarrolladores / Llaves API**, y
   confirmar que el selector de ambiente esté en **Sandbox** (no Producción) mientras se hacen
   pruebas.

### 9.2. Copiar las 4 llaves

| Llave | Prefijo (sandbox) | Dónde se usa |
|---|---|---|
| Pública | `pub_test_...` | Se configura en `appsettings.json` (no es secreta) |
| Privada | `prv_test_...` | No la usa este sistema directamente, pero Wompi la entrega junto a las demás — guardarla igual |
| Secreto de integridad | `test_integrity_...` | Firma la URL de pago — **secreta** |
| Secreto de eventos | `test_events_...` | Valida el webhook — **secreta** |

### 9.3. Configurar

La llave pública **no es secreta** — ya está en `appsettings.json` con un valor vacío, se completa
ahí mismo (o se sobrescribe por entorno en producción):

```json
"Wompi": {
  "PublicKey": "pub_test_xxxxxxxxxxxxxxxx",
  "ApiBaseUrl": "https://sandbox.wompi.co/v1",
  "CheckoutUrl": "https://checkout.wompi.co/p/"
}
```

Las dos llaves secretas sí van por `user-secrets`:

```bash
cd src/ECommerce.Web
dotnet user-secrets set "Wompi:IntegritySecret" "test_integrity_xxxxxxxxxxxxxxxx"
dotnet user-secrets set "Wompi:EventsSecret" "test_events_xxxxxxxxxxxxxxxx"
```

### 9.4. Pasar a producción

Cuando la tienda esté lista para cobrar de verdad: en el panel de Wompi cambiar el selector a
**Producción**, copiar las 4 llaves nuevas (prefijo `pub_prod_`, `prv_prod_`, `prod_integrity_`,
`prod_events_`) y actualizar los mismos 4 valores — `PublicKey`/`ApiBaseUrl` en la configuración de
producción (ver sección 11), `IntegritySecret`/`EventsSecret` como variables de entorno del
servidor. También hay que cambiar `ApiBaseUrl` a `https://production.wompi.co/v1`.

### 9.5. El webhook necesita una URL pública

Wompi manda una notificación automática a `https://tu-dominio.com/webhooks/wompi` para confirmar
cada pago — es la fuente de verdad principal (más confiable que solo esperar a que el comprador
vuelva del checkout). **Esto solo funciona si el sitio ya está publicado en un dominio con HTTPS
alcanzable desde internet** — en `localhost` Wompi no tiene forma de alcanzarlo. Mientras se
desarrolla en local, el pago sigue funcionando igual por el otro camino (cuando el comprador vuelve
del checkout, el sistema reconsulta el estado directamente a la API de Wompi), solo que sin esa
segunda confirmación de respaldo.

---

## 10. Configurar el selector de imágenes de Google (opcional)

Permite elegir la foto de un producto directamente desde Google Fotos o Google Drive en el panel
admin, en vez de pegar una URL a mano. **Es opcional** — sin configurar esto, se puede seguir
pegando URLs de imagen manualmente sin ningún problema.

1. Crear un proyecto en https://console.cloud.google.com/
2. Habilitar las APIs: **Google Picker API**, **Google Drive API**, **Google Photos Picker API**.
3. Crear credenciales → **OAuth client ID** → tipo "Web application" → agregar el origen del sitio
   en "Authorized JavaScript origins" (ej. `http://localhost:5259` en desarrollo, el dominio real en
   producción).
4. El Client ID es público (no lleva secreto), se configura directo en `appsettings.json`:
   ```bash
   cd src/ECommerce.Web
   dotnet user-secrets set "Integraciones:Google:ClientId" "xxxxxxxxxx.apps.googleusercontent.com"
   ```
5. La primera vez que se use, el navegador puede bloquear la ventana emergente del selector — hay
   que permitirla desde el ícono de "popup bloqueado" en la barra de direcciones.

---

## 11. Publicar para producción

### 11.1. Generar los archivos publicables

```bash
dotnet publish src/ECommerce.Web -c Release -o ./publicado
```

Esto genera en `./publicado` todo lo necesario para correr la aplicación sin el SDK completo de
.NET instalado — solo hace falta el **ASP.NET Core Runtime** (más liviano) en el servidor destino.

### 11.2. Configuración de producción

En vez de `user-secrets` (que solo existe en la máquina de desarrollo), en el servidor de
producción los valores sensibles van como **variables de entorno**, con doble guion bajo (`__`)
en vez de dos puntos (`:`):

```bash
# Windows (PowerShell)
$env:ConnectionStrings__DefaultConnection = "Host=...;Database=...;Username=...;Password=..."
$env:Correo__Password = "..."
$env:Wompi__IntegritySecret = "..."
$env:Wompi__EventsSecret = "..."

# Linux
export ConnectionStrings__DefaultConnection="Host=...;Database=...;Username=...;Password=..."
export Correo__Password="..."
export Wompi__IntegritySecret="..."
export Wompi__EventsSecret="..."
```

Los valores no sensibles (razón social, prefijo de factura, nombre del remitente, llave pública de
Wompi) se pueden ajustar creando `src/ECommerce.Web/appsettings.Production.json` con solo las claves
que cambian respecto a `appsettings.json` — ASP.NET Core lo combina automáticamente cuando
`ASPNETCORE_ENVIRONMENT=Production`.

### 11.3. Dónde alojarlo

Recordar: **Apache no sirve para esto**. Opciones reales:

- **Windows Server + IIS**: instalar el "ASP.NET Core Hosting Bundle" (incluye el módulo que conecta
  IIS con Kestrel), crear un sitio en IIS apuntando a la carpeta publicada.
- **Linux + Nginx/Caddy como reverse proxy**: correr `dotnet ECommerce.Web.dll` como servicio
  systemd, con Nginx o Caddy al frente manejando HTTPS y pasando el tráfico a Kestrel.
- **Un servicio administrado** (Azure App Service, Railway, Render, etc.): suben el build y manejan
  el proceso, el certificado HTTPS y el reinicio automático — la opción con menos partes que
  mantener a mano, buena para no depender de un servidor propio.

Cualquiera de las tres necesita, además, un **PostgreSQL accesible desde ese servidor** (puede ser
el mismo servidor, uno administrado como Neon/Supabase/RDS, o cualquier proveedor con PostgreSQL).

### 11.4. HTTPS es obligatorio para Wompi

El webhook de Wompi (sección 9.5) y el checkout en general requieren que el sitio esté servido por
**HTTPS** en producción — no funciona sobre HTTP plano una vez publicado.

---

## 12. Checklist antes de salir en vivo

- [ ] Cambiada la contraseña de la cuenta admin de arranque (o creada una nueva y desactivada la de arranque).
- [ ] `ConnectionStrings:DefaultConnection` apunta a la base de datos de producción, no a la de desarrollo.
- [ ] Correo configurado con credenciales reales (no Mailtrap) y probado con una compra real.
- [ ] Wompi en modo **Producción** (no Sandbox), con las 4 llaves de producción.
- [ ] El dominio de producción tiene HTTPS activo.
- [ ] Se hizo al menos una compra de prueba de punta a punta (agregar al carrito → pagar → recibir correo → ver la factura).
- [ ] `Facturacion:EmisorRazonSocial` y `Facturacion:EmisorNIT` tienen los datos reales de la tienda (hoy son un NIT de ejemplo).
- [ ] Catálogo cargado con los productos, precios y stock reales — el `DataSeeder.cs` solo aplica en una base vacía, así que el catálogo real se administra desde `/Admin/Productos` de ahí en adelante.

---

## 13. Solución de problemas comunes

**"No se encontró la cadena de conexión 'DefaultConnection'"**
No se configuró el paso 4, o se configuró en la carpeta equivocada. `dotnet user-secrets` debe
ejecutarse estando parado en `src/ECommerce.Web` (donde está el `.csproj` con el `UserSecretsId`).

**La app arranca pero el catálogo está vacío**
Es normal la primera vez — `DataSeeder` lo llena solo si la tabla `Categorias` está completamente
vacía. Si se truncó la base manualmente, basta con reiniciar la app para que se vuelva a sembrar.

**Los correos no llegan y no hay ningún error**
Revisar el log de la consola — si `Correo:SmtpHost` está vacío, el sistema lo omite a propósito sin
fallar (ver sección 8). No es un error, es el comportamiento esperado sin configurar nada ahí.

**Error de Gmail `535: Username and Password not accepted`**
La contraseña de aplicación se generó con una cuenta de Google distinta a la que está en
`Correo:Usuario`. Verificar que sea exactamente la misma cuenta.

**El pago en Wompi da error o no reconoce las llaves**
Confirmar que `Wompi:PublicKey` en `appsettings.json` coincide en ambiente (sandbox vs producción)
con `Wompi:IntegritySecret`/`Wompi:EventsSecret` configurados por `user-secrets` — mezclar llaves de
sandbox con llaves de producción (o viceversa) hace que la firma no coincida.

**No se puede crear la cuenta en Wompi**
Piden RUT incluso para el ambiente de pruebas — no hay forma de evitarlo, hay que tramitarlo primero
(ver sección 9.1).

**`dotnet ef` no se reconoce como comando**
Falta instalar la herramienta una sola vez: `dotnet tool install --global dotnet-ef`. Solo hace
falta si se van a correr migraciones a mano (sección 5) — la app las aplica sola al arrancar.
