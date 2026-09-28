# E-Commerce B2C (Colombia 2026)

E-commerce B2C construido con ASP.NET Core (.NET 10) + EF Core + PostgreSQL, siguiendo el patrón por capas Repository/Service. Ver `docs/` (a agregar) y el historial de commits para el contexto de cumplimiento normativo (Ley 1480 de 2011, estructura preliminar DIAN).

## Importante: esto NO corre bajo Apache

Aunque el proyecto vive dentro de `htdocs`, **Apache no ejecuta aplicaciones ASP.NET Core**. ASP.NET Core corre sobre su propio servidor (Kestrel). Para producción real se necesitaría IIS con el ASP.NET Core Module, o Kestrel detrás de un reverse proxy — no Apache.

## Estructura

```
src/
  ECommerce.Domain/          entidades y enums, sin dependencias externas
  ECommerce.Infrastructure/  DbContext (EF Core + PostgreSQL), Migrations, Repositories
  ECommerce.Application/     interfaces de repos (patrón Repository/Unit of Work), Services (fases siguientes)
  ECommerce.Web/             ASP.NET Core MVC, Razor Views + Bootstrap 5
tests/
  ECommerce.Tests/           xUnit
```

## Requisitos

- .NET 10 SDK
- PostgreSQL (local, puerto 5432)

## Configuración local

La cadena de conexión NO está en `appsettings.json` — se gestiona con `dotnet user-secrets` para no exponer credenciales en el repo:

```bash
cd src/ECommerce.Web
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=127.0.0.1;Port=5432;Database=ecommerceb2c;Username=ecommerce_app;Password=<tu-password>"
```

## Correr en local

```bash
dotnet build
dotnet run --project src/ECommerce.Web
```

Al iniciar, la app aplica migraciones pendientes automáticamente (`Database.MigrateAsync`) y carga un seed data mínimo de catálogo si la base está vacía.

## Cuenta admin por defecto

El seed crea el rol `Admin` y una cuenta de desarrollo si no existen:

- Email: `admin@ecommerce.local`
- Password: `Admin123!`

⚠️ **Es una cuenta de arranque para desarrollo, no una credencial de infraestructura.** Cámbiala (o elimina la cuenta y crea una nueva) antes de cualquier despliegue real. El panel de administración está en `/Admin/Productos`, `/Admin/Categorias` y `/Admin/Marcas`, protegido por `[Authorize(Roles = "Admin")]`.

## Migraciones EF Core

```bash
dotnet ef migrations add NombreMigracion --project src/ECommerce.Infrastructure --startup-project src/ECommerce.Web -o Data/Migrations
dotnet ef database update --project src/ECommerce.Infrastructure --startup-project src/ECommerce.Web
```

## Configurar selectores de imagen (Google Fotos / Google Drive)

En `/Admin/Productos/Crear` y `/Editar` hay dos botones para elegir la imagen del producto
directamente desde Google Fotos o Google Drive, en vez de pegar una URL a mano. Cada botón se
descarga la foto elegida y la guarda localmente en `wwwroot/uploads/productos/` (las URLs que dan
esos pickers son temporales, no sirven para guardarlas tal cual).

Mientras no se configure el Client ID de abajo, los botones aparecen deshabilitados — el resto del
formulario (pegar la URL a mano) sigue funcionando igual que siempre.

### Google (Drive + Fotos, mismo Client ID)

1. Crear un proyecto en [Google Cloud Console](https://console.cloud.google.com/).
2. Habilitar las APIs: **Google Picker API**, **Google Drive API** y **Google Photos Picker API**.
3. Crear credenciales → **OAuth client ID** → tipo "Web application" → agregar el origen del sitio
   (ej. `http://localhost:5259` en dev) en "Authorized JavaScript origins".
4. Copiar el Client ID (es público, no lleva secreto) y configurarlo:
   ```bash
   cd src/ECommerce.Web
   dotnet user-secrets set "Integraciones:Google:ClientId" "<tu-client-id>.apps.googleusercontent.com"
   ```
5. Si el navegador bloquea la ventana de Google Fotos, la app muestra un botón "Abrir Google Fotos"
   para abrirla con un segundo clic. Probar en Chrome/Edge: el navegador integrado de VS Code
   bloquea las ventanas emergentes y los logins OAuth.

En producción (Render), va como variable de entorno `Integraciones__Google__ClientId`. Este valor va en `appsettings.Production.json` o como variable de entorno — igual
que la cadena de conexión, nunca hardcodeado en `appsettings.json`.

## Configurar envío de correos

La app manda correos transaccionales (confirmación de compra, cambios de estado, retracto) en los
puntos clave del ciclo de un pedido. Mientras no se configure `Correo:SmtpHost`, no se manda nada —
la app funciona igual, solo queda un aviso en el log ("correo no configurado, se omite el envío").

**Recomendado para pruebas: [Mailtrap](https://mailtrap.io/)** — atrapa los correos en una bandeja
de pruebas, sin mandarlos a destinatarios reales. Plan gratuito, alcanza de sobra para desarrollo.

1. Crear una cuenta gratis en Mailtrap → Email Testing → copiar el host, puerto, usuario y
   contraseña del inbox de pruebas.
2. Configurar:
   ```bash
   cd src/ECommerce.Web
   dotnet user-secrets set "Correo:SmtpHost" "sandbox.smtp.mailtrap.io"
   dotnet user-secrets set "Correo:SmtpPort" "587"
   dotnet user-secrets set "Correo:Usuario" "<tu-usuario-de-mailtrap>"
   dotnet user-secrets set "Correo:Password" "<tu-password-de-mailtrap>"
   dotnet user-secrets set "Correo:RemitenteEmail" "no-responder@ecommerce-b2c.local"
   ```

**Alternativa con Gmail** (correos reales, requiere una [contraseña de aplicación](https://myaccount.google.com/apppasswords), no la contraseña normal de la cuenta):
```bash
dotnet user-secrets set "Correo:SmtpHost" "smtp.gmail.com"
dotnet user-secrets set "Correo:SmtpPort" "587"
dotnet user-secrets set "Correo:Usuario" "tu-correo@gmail.com"
dotnet user-secrets set "Correo:Password" "<tu-contraseña-de-aplicación>"
dotnet user-secrets set "Correo:RemitenteEmail" "tu-correo@gmail.com"
```

`Correo:Password` **nunca** va en `appsettings.json` — solo por `user-secrets` en dev, o variable
de entorno en producción, mismo criterio que la cadena de conexión.

## Asistente de compras (chat con IA)

El botón flotante de la esquina inferior derecha es un asistente de compras real (Claude/Anthropic,
con *tool use*): busca en el catálogo, consulta stock/precio real y el estado de los pedidos de quien
esté logueado — nunca inventa precios ni stock, todo pasa por `IProductoService`/`IPedidoService`, las
mismas fuentes que usa el resto del sitio. Sin configurar la API key, el chat sigue apareciendo pero
responde "todavía no está configurado" en vez de fallar.

```bash
cd src/ECommerce.Web
dotnet user-secrets set "Anthropic:ApiKey" "sk-ant-..."
```

La key se consigue en [console.anthropic.com](https://console.anthropic.com) (API Keys → Create Key;
hay que agregar un método de pago, se cobra por uso). En producción va como variable de entorno
`Anthropic__ApiKey`, nunca en `appsettings.json`.

## Estado del proyecto

Ciclo completo de compra funcionando de punta a punta:

- **Catálogo y búsqueda** — filtros dinámicos, buscador con debounce, insensible a tildes.
- **Carrito de compras** — invitado (localStorage) y autenticado (BD), con sincronización al loguearse.
- **Panel de administración** — CRUD de productos/categorías/marcas, con selector de imagen desde Google Fotos/Google Drive.
- **Checkout, inventario e pedidos** — reserva temporal de stock, pago simulado, gestión de pedidos (cliente y admin).
- **Factura/documento equivalente PDF** — se emite automáticamente al pagar, numeración consecutiva, estructura preliminar DIAN.
- **Derecho de retracto** (Art. 47, Ley 1480) y **cancelación de pedido** — ambos devuelven el stock al inventario.
- **Dashboard de ventas** (admin) — ventas totales, ticket promedio, ventas por día y productos más vendidos, con gráficas (Chart.js).
- **Notificaciones por correo** — confirmación de compra, cambios de estado, cancelación y retracto.
- **Asistente de compras con IA** (Claude + tool use) — busca productos, consulta precio/stock/pedidos reales.

67 tests automatizados en verde. Ver `.claude/HISTORIAL_CONVERSACION.md` (no versionado) para el detalle fase por fase.


Imagen del proyecto:<img width="1901" height="865" alt="image" src="https://github.com/user-attachments/assets/50f6f523-928d-4f3c-b6fd-3aaf2ce742ae" />
