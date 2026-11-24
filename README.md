# BatteryStats [![v0.7.0](https://img.shields.io/badge/v0.7.0-00E5A0?style=for-the-badge&labelColor=131720)](https://github.com/Edo-ado/BatteryStats/releases/tag/v0.7.0)

<!-- Al publicar una versión, actualizar aquí, en Directory.Build.props (<Version>) y en CHANGELOG.md. -->

App de escritorio para Windows que detecta periféricos inalámbricos (Bluetooth LE, Bluetooth Clásico
y receptores USB 2.4 GHz) y muestra su batería, su estado de carga y su información (nombre, marca,
tipo), con acceso desde la barra de tareas.

## Instalar
Descarga `BatteryStats-win-Setup.exe` de la [última release](https://github.com/Edo-ado/BatteryStats/releases/latest) y ábrelo.
- No pide administrador: se instala para tu usuario en `%LocalAppData%\BatteryStats` y crea un acceso directo en el menú Inicio.
- Incluye .NET: funciona en Windows 10 (1809+) / 11 x64 sin instalar nada más.
- Se desinstala desde **Configuración → Aplicaciones**. Tu configuración (`%APPDATA%\BatteryStats`) se conserva.

Para generar el instalador: `powershell -ExecutionPolicy Bypass -File toolsuild-installer.ps1`
(requiere `dotnet tool install -g vpk --version 1.2.161`).

## Cómo ejecutar (desarrollo)
Requiere el SDK de .NET 9.

| Qué | Comando |
|---|---|
| App | `dotnet run --project src/BatteryStats.App` |
| Diagnóstico de dispositivos | `dotnet run --project tools/BatteryStats.Diagnostics -- --raw` |
| Pruebas | `dotnet test` |
| Exportar iconos de bandeja a PNG (revisión visual) | `dotnet run --project src/BatteryStats.App -- --export-tray-icons <carpeta>` |

## Bandeja del sistema
- Icono de la app: el clic abre la ventana; el menú tiene Abrir, Actualizar y Salir; el tooltip resume todas las baterías.
- Un icono por dispositivo fijado, con el % y una barra (verde/ámbar/rojo; celeste si está cargando).
- Cerrar la ventana la oculta en la bandeja. Solo hay una instancia: abrirla de nuevo muestra la ventana existente.
- Los dispositivos fijados se eligen en cada tarjeta ("Mostrar en la barra de tareas") y se guardan en `%APPDATA%\BatteryStats\settings.json`.

## Estructura
- `src/BatteryStats.Core`: dominio, catálogo de marcas (`Data/brands.json`), clasificadores y fusión de dispositivos.
- `src/BatteryStats.Providers.Windows`: proveedores BLE GATT, PnP (batería de Windows) e HID.
- `src/BatteryStats.App`: interfaz Avalonia (MVVM).
- `tools/BatteryStats.Diagnostics`: herramienta de consola de la Fase 0.
- `tests/BatteryStats.Core.Tests`: pruebas unitarias.

## Documentación
- [01 — Investigación de tecnologías](docs/01-investigacion-tecnologias.md)
- [02 — Arquitectura de software (opciones)](docs/02-arquitectura.md)
- [03 — Plan de desarrollo](docs/03-plan-desarrollo.md)
- [04 — Consumo de recursos](docs/04-recursos.md)

## Requisitos de producto
- Interfaz oscura, moderna y con estilo gamer; nítida, sin información de relleno ni emojis.
- Detecta mouse, teclado, auriculares y parlantes.
- Clasifica cada dispositivo como de marca conocida o genérico.
- Muestra el nivel de batería y si está cargando.
- Muestra los dispositivos preferidos en la barra de tareas (bandeja del sistema).
- Incluye enlaces al software oficial del fabricante cuando existe.
- Plataforma inicial: Windows 10/11. Después: Apple (ver nota sobre iOS frente a macOS en el doc 01).
