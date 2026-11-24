# 02 — Arquitectura de software

> **Decisión (2026-11-24):** C# / .NET 9 + Avalonia 11, monolito modular con proveedores (B1 + B3 interno).
> Implementado en `src/`. Los proveedores activos son BLE GATT, PnP y HID.

Hay dos decisiones independientes:
- **A. Stack tecnológico** (lenguaje y framework de interfaz).
- **B. Estructura interna** (cómo se organizan los procesos y los módulos).

---

## A. Opciones de stack

Requisitos que más pesan: acceso **nativo** a WinRT Bluetooth, HID Win32 y bandeja del sistema;
interfaz oscura con estilo gamer y **nítida**; consumo bajo (la app vive en segundo plano); y la
posibilidad de llevarla a macOS más adelante.

### Opción 1 — C# / .NET 8 + Avalonia UI ⭐ Recomendada
| Ventajas | Desventajas |
|---|---|
| Acceso directo a WinRT (`Windows.Devices.Bluetooth`) y a Win32 (HID, SetupAPI) desde C# | El ecosistema de componentes es más chico que el web |
| Avalonia: interfaz con estilos totalmente personalizables, buen rendimiento y **icono de bandeja integrado** (`TrayIcon`) | El binario es más pesado que con Tauri (~30–60 MB autocontenido; menos con *trimming*) |
| **Multiplataforma** (Windows, macOS, Linux) para la fase futura | Hay que aprender XAML/MVVM si no lo conoces |
| Un solo lenguaje para la lógica de bajo nivel y la interfaz; buen depurador | |
| Bibliotecas maduras: `HidSharp` / `HidApi.Net`, `CommunityToolkit.Mvvm` | |

### Opción 2 — C# / .NET 8 + WinUI 3 (Windows App SDK)
| Ventajas | Desventajas |
|---|---|
| El aspecto más nativo de Windows 11 (Mica, Fluent), integración total con WinRT | **Solo Windows**: la fase de macOS requeriría reescribir la interfaz |
| Camino directo a los Widgets de Windows 11 | Sin icono de bandeja nativo (se necesita H.NotifyIcon o similar) |
| | El empaquetado y la herramienta todavía tienen asperezas |

### Opción 3 — Tauri 2 (núcleo en Rust + interfaz web en HTML/CSS/TS)
| Ventajas | Desventajas |
|---|---|
| Binario muy liviano (~5–10 MB) y poca RAM; usa WebView2 | **Dos lenguajes** (Rust + TypeScript); Rust tiene una curva de aprendizaje alta |
| Con CSS se logra fácilmente un estilo gamer y se itera rápido | Más plomería: puente de comandos entre Rust y la web |
| Rust: `windows-rs` (WinRT + Win32), `hidapi`, `btleplug`; bandeja integrada | La interfaz web puede verse menos nativa sin cuidado |
| Multiplataforma (incluido macOS) | |

### Opción 4 — Flutter Desktop (Dart) — stack que ya usas en SaldoLocal
| Ventajas | Desventajas |
|---|---|
| Ya lo conoces; interfaz muy personalizable y fluida | El acceso a WinRT Bluetooth y HID requiere **FFI o plugins nativos en C++** propios: es la parte central de la app |
| Multiplataforma (Windows, macOS) | La bandeja y los *flyouts* dependen de paquetes de terceros |
| | Más RAM en reposo que las opciones nativas o Tauri |

### Opción 5 — Electron
| Ventajas | Desventajas |
|---|---|
| Ecosistema web enorme | Pesado (150 MB+, mucha RAM) para una app residente en la bandeja; addons nativos para HID/BLE |

**Recomendación:** **Opción 1 (C# + Avalonia)**. El 70 % del trabajo es integración con APIs de
Windows (Bluetooth, HID, PnP, bandeja), y .NET es el lenguaje con mejor soporte para eso. Además,
Avalonia permite el estilo gamer y deja abierta la puerta a macOS.
Si prefieres priorizar un binario mínimo y una interfaz web, la alternativa sólida es la **Opción 3 (Tauri)**.

---

## B. Opciones de estructura interna

### B1. Monolito modular (un solo proceso) ⭐ Recomendada para empezar
Una sola app: interfaz, bandeja y servicios de detección en el mismo proceso, separados en proyectos o capas.

| Ventajas | Desventajas |
|---|---|
| Simple de desarrollar, depurar y distribuir | Si un proveedor nativo se cuelga, puede tumbar toda la app (se mitiga con try/catch y *timeouts* por proveedor) |
| Ninguno de los accesos necesarios requiere administrador | La interfaz y el sondeo comparten ciclo de vida |

### B2. Servicio en segundo plano + cliente de interfaz (IPC)
Un proceso *agent* sin ventana (o servicio de Windows) lee los dispositivos; la interfaz se conecta por named pipes o gRPC.

| Ventajas | Desventajas |
|---|---|
| La interfaz se puede cerrar sin perder el monitoreo ni el historial | Dos procesos, protocolo IPC y versiones que mantener sincronizadas |
| Aísla fallos de drivers y SDKs | Un **servicio de Windows** corre en la sesión 0: no puede mostrar la bandeja y tiene otro contexto de Bluetooth. Haría falta un *agent* por usuario |
| Facilita widgets y otros clientes futuros | Más complejo para un proyecto personal en su fase inicial |

### B3. Núcleo + proveedores como plugins dinámicos
Los proveedores (Logitech, Razer, etc.) se cargan como ensamblados o DLL externos.

| Ventajas | Desventajas |
|---|---|
| Se agregan marcas sin recompilar la app; abierto a la comunidad | Versionado de la API de plugins, seguridad al cargar código externo |

**Recomendación:** empezar con **B1 diseñado como B3 interno**: un proceso, pero con una
interfaz `IBatteryProvider` limpia. Si más adelante hace falta, la capa de servicios se mueve a un
*agent* aparte (B2) sin tocar el dominio.

---

## Arquitectura propuesta (Clean / Hexagonal + MVVM)

```
BatteryStats.sln
├─ src/
│  ├─ BatteryStats.Core            Dominio puro, sin dependencias de Windows
│  │   ├─ Device, DeviceKind (Mouse/Keyboard/Headset/Speaker/Other), Transport (BLE/BTClassic/Dongle24G/USB)
│  │   ├─ BatteryInfo (Percent?, ChargingState, Source, Timestamp)
│  │   ├─ IBatteryProvider          (Detect → Read → Watch)
│  │   ├─ DeviceRegistry            (fusiona resultados de varios proveedores y deduplica)
│  │   └─ BrandCatalog / BrandClassifier (genérico frente a marca conocida, URL del software)
│  │
│  ├─ BatteryStats.Providers.Windows  Adaptadores de Windows
│  │   ├─ BleGattProvider            (Battery Service 0x180F + DIS 0x180A)
│  │   ├─ PnpBatteryProvider         (propiedad {104EA319…} 2: BT Clásico + respaldo)
│  │   ├─ HidEnumerator              (VID/PID, cadenas, usages; eventos de conexión)
│  │   ├─ LogitechHidppProvider
│  │   ├─ RazerProvider
│  │   ├─ CorsairIcueProvider
│  │   └─ HeadsetProvider (protocolos basados en HeadsetControl)
│  │
│  ├─ BatteryStats.App              Avalonia + MVVM
│  │   ├─ Views: Dashboard, DeviceDetail, Settings, TrayFlyout
│  │   ├─ Tray: TrayIconRenderer (dibuja el % en un icono de 16/20/24/32 px según el DPI)
│  │   └─ Theme: paleta oscura, tipografía, acentos
│  │
│  └─ BatteryStats.Data
│      ├─ brands.json  (marcas, VIDs, patrones, URLs de software, logos)
│      └─ usb.ids (subconjunto)
└─ tests/
   ├─ Core.Tests      (clasificador de marcas, fusión y deduplicación)
   └─ Providers.Tests (parseo de reportes HID++/Razer con datos capturados)
```

### Flujo de datos
1. `DeviceWatcher` + notificaciones HID detectan una conexión o desconexión.
2. Cada proveedor responde con `CanHandle(device)`: el más específico tiene prioridad
   (por ejemplo, Logitech HID++ por encima del PnP genérico).
3. El proveedor elegido lee la batería y la deja en observación (notificaciones GATT o sondeo cada 30–60 s).
4. `DeviceRegistry` publica los cambios (`IObservable` / eventos) → los ViewModels actualizan la interfaz
   y el `TrayIconRenderer` redibuja.
5. Las alertas (batería baja, carga completa) usan notificaciones *toast* de Windows.

### Deduplicación (importante)
Un mismo mouse puede aparecer como dispositivo BLE, como nodo PnP y como HID. Clave de fusión:
dirección BT o (VID, PID, número de serie o índice dentro del receptor). Si no hay coincidencia
segura, se usa el nombre normalizado como último recurso.
