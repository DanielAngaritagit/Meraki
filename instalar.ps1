<#
    Instalador guiado — ecommerce-b2c (Meraki Shop)

    Automatiza lo que SÍ se puede automatizar (instalar .NET SDK y PostgreSQL si faltan, crear la
    base de datos y el usuario de la app, guardar la cadena de conexión, compilar el proyecto).

    Lo que NO se puede automatizar (crear cuentas en servicios externos — correo, Wompi, Google)
    se pregunta de forma opcional y se puede saltar; el detalle completo de cada uno está en
    INSTALACION.md.

    Uso: doble clic en Instalar.bat, o desde una terminal:
        powershell -ExecutionPolicy Bypass -File instalar.ps1
#>

$ErrorActionPreference = 'Stop'

function Write-Paso($texto) { Write-Host "`n==> $texto" -ForegroundColor Cyan }
function Write-Ok($texto) { Write-Host "    OK: $texto" -ForegroundColor Green }
function Write-Advertencia($texto) { Write-Host "    Aviso: $texto" -ForegroundColor Yellow }
function Write-ErrorPropio($texto) { Write-Host "    Error: $texto" -ForegroundColor Red }

function New-RandomPassword([int]$Length = 24) {
    # Solo alfanumérico a propósito: la contraseña va dentro de una cadena de conexión separada
    # por ";" y "=" — un símbolo ahí adentro podría romper el parseo sin que sea obvio por qué.
    $chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    -join (1..$Length | ForEach-Object { $chars[(Get-Random -Maximum $chars.Length)] })
}

function ConvertFrom-SecureStringPlano($secureString) {
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureString)
    try { [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

function Update-SessionPath {
    # Un programa recién instalado por winget actualiza el PATH del registro, pero esta terminal ya
    # cargó el suyo al abrir — sin esto, "dotnet"/"psql" seguirían sin encontrarse en esta misma sesión
    # aunque la instalación haya sido exitosa.
    $machinePath = [System.Environment]::GetEnvironmentVariable("Path", "Machine")
    $userPath = [System.Environment]::GetEnvironmentVariable("Path", "User")
    $env:Path = "$machinePath;$userPath"
}

Write-Host "===================================================" -ForegroundColor DarkGray
Write-Host "  Instalador guiado — ecommerce-b2c (Meraki Shop)" -ForegroundColor White
Write-Host "===================================================" -ForegroundColor DarkGray

# Verificar que se está corriendo desde la raíz del repo (donde vive este mismo script).
$raiz = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $raiz
if (-not (Test-Path "src/ECommerce.Web/ECommerce.Web.csproj")) {
    Write-ErrorPropio "Este script debe correrse desde la raíz del proyecto (no se encontró src/ECommerce.Web)."
    exit 1
}

$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) {
    Write-Advertencia "No estás corriendo esta terminal como Administrador. Si la instalación de .NET o PostgreSQL falla más abajo, cierra esto y vuelve a intentar con 'Ejecutar como administrador'."
}

# ============================================================
# Paso 0 — winget (lo que este script usa para instalar todo lo demás)
# ============================================================
Write-Paso "Verificando winget (gestor de paquetes de Windows)..."
$winget = Get-Command winget -ErrorAction SilentlyContinue
if (-not $winget) {
    Write-ErrorPropio "No se encontró 'winget' en este equipo — sin él, este script no puede instalar .NET ni PostgreSQL automáticamente."
    Write-Host "Viene incluido en 'App Installer', instalable gratis desde la Microsoft Store:" -ForegroundColor Yellow
    Write-Host "  https://apps.microsoft.com/detail/9nblggh4nns1" -ForegroundColor Yellow
    Write-Host "También suele venir de fábrica en Windows 11 y en Windows 10 actualizado. Instálalo y vuelve a correr este script." -ForegroundColor Yellow
    Write-Host "(Alternativa: instala .NET SDK 10 y PostgreSQL a mano siguiendo INSTALACION.md, sección 1, y vuelve a correr el script — detecta lo que ya esté instalado y salta esos pasos.)" -ForegroundColor Yellow
    exit 1
}
Write-Ok "winget disponible."

# ============================================================
# Paso 1 — .NET SDK 10
# ============================================================
Write-Paso "Verificando .NET SDK 10..."
$dotnetOk = $false
try {
    $version = (dotnet --version 2>$null)
    if ($version -like "10.*") {
        Write-Ok ".NET SDK $version ya está instalado."
        $dotnetOk = $true
    } elseif ($version) {
        Write-Advertencia "Se encontró .NET $version, pero este proyecto necesita la versión 10.x."
    }
} catch {
    Write-Advertencia ".NET SDK no está instalado."
}

if (-not $dotnetOk) {
    Write-Paso "Instalando .NET SDK 10 con winget (puede tardar unos minutos)..."
    winget install --id Microsoft.DotNet.SDK.10 --silent --accept-package-agreements --accept-source-agreements

    Update-SessionPath
    $version = (dotnet --version 2>$null)
    if ($version -like "10.*") {
        Write-Ok ".NET SDK $version instalado y disponible."
        $dotnetOk = $true
    } else {
        Write-Advertencia "Se instaló, pero esta terminal todavía no lo reconoce en el PATH."
        Read-Host "Cierra esta ventana, abre una terminal nueva, entra de nuevo a la carpeta del proyecto y vuelve a correr Instalar.bat (Enter para salir)" | Out-Null
        exit 0
    }
}

# ============================================================
# Paso 2 — PostgreSQL
# ============================================================
Write-Paso "Verificando PostgreSQL..."

function Find-Psql {
    $cmd = Get-Command psql -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidatos = Get-ChildItem "C:\Program Files\PostgreSQL" -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending
    foreach ($c in $candidatos) {
        $p = Join-Path $c.FullName "bin\psql.exe"
        if (Test-Path $p) { return $p }
    }
    return $null
}

$psql = Find-Psql
if ($psql) {
    Write-Ok "PostgreSQL encontrado: $psql"
} else {
    Write-Advertencia "PostgreSQL no está instalado."
    Write-Paso "Instalando PostgreSQL 18 con winget (puede tardar varios minutos y puede abrir un instalador gráfico)..."
    winget install --id PostgreSQL.PostgreSQL.18 --silent --accept-package-agreements --accept-source-agreements
    Write-Host "Si se abrió un asistente de instalación, complétalo dejando el puerto en 5432 y anota la contraseña que le pongas al usuario 'postgres' — la vas a necesitar en el siguiente paso." -ForegroundColor Yellow
    Read-Host "Presiona Enter cuando la instalación de PostgreSQL haya terminado" | Out-Null
    Update-SessionPath
    $psql = Find-Psql
    if (-not $psql) {
        Write-ErrorPropio "No se encontró psql.exe después de instalar. Instálalo manualmente desde https://www.postgresql.org/download/ y vuelve a correr este script."
        exit 1
    }
    Write-Ok "PostgreSQL encontrado: $psql"
}

# ============================================================
# Paso 3 — Crear base de datos y usuario de la app
# ============================================================
Write-Paso "Configurando la base de datos..."
Write-Host "Necesito la contraseña del superusuario 'postgres' de tu instalación de PostgreSQL (la que definiste al instalarlo)."
$pgSuperPasswordSecure = Read-Host "Contraseña de 'postgres'" -AsSecureString
$pgSuperPassword = ConvertFrom-SecureStringPlano $pgSuperPasswordSecure

$dbName = "ecommerceb2c"
$dbUser = "ecommerce_app"
$dbPassword = New-RandomPassword

$env:PGPASSWORD = $pgSuperPassword
try {
    function Invoke-Psql([string]$Sql, [string]$Database = "postgres") {
        & $psql -h 127.0.0.1 -p 5432 -U postgres -d $Database -t -A -c $Sql 2>&1
    }

    $pruebaConexion = Invoke-Psql "SELECT 1;"
    if ($pruebaConexion -notmatch "1") {
        Write-ErrorPropio "No se pudo conectar a PostgreSQL con esa contraseña. Verifica la contraseña del usuario 'postgres' y vuelve a correr el script."
        exit 1
    }
    Write-Ok "Conexión a PostgreSQL verificada."

    $dbExiste = (Invoke-Psql "SELECT 1 FROM pg_database WHERE datname='$dbName';") -match "1"
    if ($dbExiste) {
        Write-Advertencia "La base de datos '$dbName' ya existe — no se vuelve a crear."
    } else {
        Invoke-Psql "CREATE DATABASE $dbName;" | Out-Null
        Write-Ok "Base de datos '$dbName' creada."
    }

    $userExiste = (Invoke-Psql "SELECT 1 FROM pg_roles WHERE rolname='$dbUser';") -match "1"
    if ($userExiste) {
        Write-Advertencia "El usuario '$dbUser' ya existía — se le asigna una contraseña nueva."
        Invoke-Psql "ALTER USER $dbUser WITH PASSWORD '$dbPassword';" | Out-Null
    } else {
        Invoke-Psql "CREATE USER $dbUser WITH PASSWORD '$dbPassword';" | Out-Null
        Write-Ok "Usuario '$dbUser' creado."
    }

    Invoke-Psql "GRANT ALL PRIVILEGES ON DATABASE $dbName TO $dbUser;" | Out-Null
    Invoke-Psql "GRANT ALL ON SCHEMA public TO $dbUser;" $dbName | Out-Null
    Write-Ok "Permisos otorgados sobre '$dbName'."
} finally {
    Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
}

# ============================================================
# Paso 4 — Cadena de conexión (user-secrets)
# ============================================================
Write-Paso "Guardando la cadena de conexión con user-secrets..."
Push-Location "src/ECommerce.Web"
try {
    dotnet user-secrets init | Out-Null
    $connString = "Host=127.0.0.1;Port=5432;Database=$dbName;Username=$dbUser;Password=$dbPassword"
    dotnet user-secrets set "ConnectionStrings:DefaultConnection" $connString | Out-Null
    Write-Ok "Cadena de conexión guardada (no queda en ningún archivo del proyecto)."
} finally {
    Pop-Location
}

# ============================================================
# Paso 5 — Configuración opcional (correo, Wompi, Google)
# ============================================================
Write-Paso "Configuración opcional: correo, pagos (Wompi) y selector de imágenes (Google)"
Write-Host "Estos tres requieren cuentas en servicios externos que este script no puede crear por ti." -ForegroundColor Yellow
Write-Host "Puedes configurarlos ahora si ya tienes las credenciales, o saltarlos y hacerlo después — el sistema funciona igual sin ellos, ver INSTALACION.md secciones 8, 9 y 10." -ForegroundColor Yellow

$pendientes = @()

$hacerCorreo = Read-Host "`n¿Ya tienes credenciales SMTP (Mailtrap o Gmail) y quieres configurarlas ahora? (s/n)"
if ($hacerCorreo -eq 's') {
    Push-Location "src/ECommerce.Web"
    try {
        $smtpHost = Read-Host "Correo:SmtpHost (ej. smtp.gmail.com o sandbox.smtp.mailtrap.io)"
        $smtpPort = Read-Host "Correo:SmtpPort (ej. 587)"
        $smtpUser = Read-Host "Correo:Usuario"
        $smtpPassSecure = Read-Host "Correo:Password" -AsSecureString
        $smtpPass = ConvertFrom-SecureStringPlano $smtpPassSecure
        $smtpFrom = Read-Host "Correo:RemitenteEmail"
        dotnet user-secrets set "Correo:SmtpHost" $smtpHost | Out-Null
        dotnet user-secrets set "Correo:SmtpPort" $smtpPort | Out-Null
        dotnet user-secrets set "Correo:Usuario" $smtpUser | Out-Null
        dotnet user-secrets set "Correo:Password" $smtpPass | Out-Null
        dotnet user-secrets set "Correo:RemitenteEmail" $smtpFrom | Out-Null
        Write-Ok "Correo configurado."
    } finally { Pop-Location }
} else {
    $pendientes += "Correo (notificaciones por email) — INSTALACION.md sección 8"
}

$hacerWompi = Read-Host "`n¿Ya tienes las 4 llaves de Wompi (comercios.wompi.co) y quieres configurarlas ahora? (s/n)"
if ($hacerWompi -eq 's') {
    Push-Location "src/ECommerce.Web"
    try {
        $wompiPublic = Read-Host "Wompi PublicKey (pub_test_... o pub_prod_...)"
        $wompiIntegrity = Read-Host "Wompi IntegritySecret" -AsSecureString
        $wompiIntegrityPlano = ConvertFrom-SecureStringPlano $wompiIntegrity
        $wompiEvents = Read-Host "Wompi EventsSecret" -AsSecureString
        $wompiEventsPlano = ConvertFrom-SecureStringPlano $wompiEvents
        dotnet user-secrets set "Wompi:PublicKey" $wompiPublic | Out-Null
        dotnet user-secrets set "Wompi:IntegritySecret" $wompiIntegrityPlano | Out-Null
        dotnet user-secrets set "Wompi:EventsSecret" $wompiEventsPlano | Out-Null
        Write-Ok "Wompi configurado (recuerda ajustar Wompi:ApiBaseUrl en appsettings.json si es producción)."
    } finally { Pop-Location }
} else {
    $pendientes += "Wompi (pagos reales) — INSTALACION.md sección 9 (ojo: requiere RUT para registrarse)"
}

$hacerGoogle = Read-Host "`n¿Ya tienes el Client ID de Google (selector de imágenes) y quieres configurarlo ahora? (s/n)"
if ($hacerGoogle -eq 's') {
    Push-Location "src/ECommerce.Web"
    try {
        $googleClientId = Read-Host "Integraciones:Google:ClientId"
        dotnet user-secrets set "Integraciones:Google:ClientId" $googleClientId | Out-Null
        Write-Ok "Google Client ID configurado."
    } finally { Pop-Location }
} else {
    $pendientes += "Google Picker (importar imágenes desde Drive/Fotos, opcional) — INSTALACION.md sección 10"
}

# ============================================================
# Paso 6 — Compilar
# ============================================================
Write-Paso "Restaurando paquetes y compilando..."
dotnet restore
dotnet build
Write-Ok "Compilación exitosa."

# ============================================================
# Resumen final
# ============================================================
Write-Host "`n===================================================" -ForegroundColor DarkGray
Write-Host "  Listo" -ForegroundColor White
Write-Host "===================================================" -ForegroundColor DarkGray
Write-Host "`nCuenta de administrador por defecto:"
Write-Host "  Email:      admin@ecommerce.local"
Write-Host "  Contraseña: Admin123!"
Write-Host "  (cámbiala antes de operar con clientes reales — INSTALACION.md sección 7)" -ForegroundColor Yellow

if ($pendientes.Count -gt 0) {
    Write-Host "`nQuedó pendiente configurar (el sistema funciona igual sin esto):" -ForegroundColor Yellow
    foreach ($p in $pendientes) { Write-Host "  - $p" -ForegroundColor Yellow }
}

$iniciar = Read-Host "`n¿Iniciar el servidor ahora? (s/n)"
if ($iniciar -eq 's') {
    Write-Host "`nIniciando en http://localhost:5259 — presiona Ctrl+C para detenerlo.`n" -ForegroundColor Cyan
    dotnet run --project src/ECommerce.Web
} else {
    Write-Host "`nPara iniciarlo más tarde: dotnet run --project src/ECommerce.Web"
}
