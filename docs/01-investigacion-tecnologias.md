# 01 — Investigación de tecnologías

Objetivo: leer **batería, estado de carga e identidad** (nombre, marca, modelo) de periféricos
(mouse, teclado, auriculares, parlantes) conectados por **Bluetooth LE**, **Bluetooth Clásico**
y **receptores USB 2.4 GHz**, en **Windows 10/11**.

> Conclusión clave: **no existe una API única** que dé la batería de todos los dispositivos.
> Hay protocolos estándar (Bluetooth) que cubren gran parte de los dispositivos BT, y protocolos
> **propietarios por marca** para los dongles 2.4 GHz. La app tiene que tener un sistema de
> **proveedores** (uno por protocolo o marca) que se combinan.

---

## 1. Mapa de cobertura

| Conexión | Tipo de dispositivo típico | Cómo se obtiene la batería | Estado de carga | Dificultad |
|---|---|---|---|---|
| Bluetooth LE (BLE) | Mouse, teclados, algunos auriculares | GATT **Battery Service** (estándar) | Solo si el dispositivo expone *Battery Power State* / *Battery Level Status* | Baja |
| Bluetooth Clásico | Auriculares, parlantes, headsets | Propiedad PnP que Windows ya rellena (indicador HFP) | Casi nunca | Baja |
| USB 2.4 GHz — Logitech (Unifying, Bolt, Lightspeed) | Mouse, teclados, headsets G | Protocolo **HID++ 2.0** | Sí | Media |
| USB 2.4 GHz — Razer (HyperSpeed) | Mouse, teclados, headsets | Reportes HID propietarios (documentados por OpenRazer) | Sí | Media |
| USB 2.4 GHz — Corsair (Slipstream) | Mouse, teclados, headsets | **iCUE SDK** (requiere iCUE) o HID propietario | Sí | Media-alta |
| USB 2.4 GHz — SteelSeries, HyperX, otros headsets | Headsets inalámbricos | Reportes HID propietarios (documentados por HeadsetControl) | A veces | Media |
| USB 2.4 GHz — genéricos | Combos baratos mouse/teclado | Normalmente **no exponen batería** | No | No viable en general |
| Cableado USB | Cualquiera | No aplica (sin batería) | — | — |

Los dispositivos genéricos 2.4 GHz se detectan e identifican igual, pero hay que mostrar
"batería no disponible" de forma honesta en lugar de inventar un valor.

---

## 2. Bluetooth Low Energy (BLE)

**Estándar:** GATT Battery Service `0x180F`
- `0x2A19` Battery Level: porcentaje 0–100, con notificaciones (actualización en vivo, sin polling).
- `0x2A1A` Battery Power State (antiguo) y `0x2BED` Battery Level Status (BAS 1.1): incluyen
  "cargando / descargando / conectado a la corriente". Pocos periféricos los implementan.

**Identidad:**
- Device Information Service `0x180A`: Manufacturer Name (`0x2A29`), Model Number (`0x2A24`),
  **PnP ID** (`0x2A50`), que trae el VID/PID y la fuente del VID (Bluetooth SIG o USB-IF).
- Appearance (`0x2A01`): indica si es mouse, teclado, headset, etc.

**API en Windows:** WinRT `Windows.Devices.Bluetooth` y `Windows.Devices.Bluetooth.GenericAttributeProfile`
(`BluetoothLEDevice`, `GattDeviceService`, `GattCharacteristic.ValueChanged`).
Para enumerar se usa `Windows.Devices.Enumeration.DeviceWatcher` con el selector
`BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)`.

**Advertencia:** en ratones y teclados BLE (HID over GATT), Windows se queda con el servicio HID.
El Battery Service **normalmente sigue siendo legible**, pero hay que validarlo con dispositivos reales
en la fase de prototipo. Si falla, el plan B es la propiedad PnP del punto 3.

## 3. Bluetooth Clásico (BR/EDR)

Auriculares y parlantes informan su batería al host mediante el perfil **HFP** (indicador de batería
de HF / comando Apple `AT+IPHONEACCEV`). Windows 10 (desde 1809) y 11 ya leen ese valor y lo guardan
como **propiedad del dispositivo** (es lo que se ve en Configuración → Bluetooth):

- Clave de propiedad PnP: `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` (batería en %).
- Se lee con SetupAPI / `CM_Get_DevNode_PropertyW`, o con
  `DeviceInformation.CreateFromIdAsync(id, ["{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"])`.
- Prueba rápida en PowerShell:
  `Get-PnpDevice -Class Bluetooth | Get-PnpDeviceProperty -KeyName '{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2'`

Ventaja: no hay que abrir conexiones propias ni pelear con el driver de audio.
Limitación: el valor solo existe mientras el dispositivo está conectado y en perfil HFP, y no trae
estado de carga. Esta misma propiedad también aparece en muchos dispositivos BLE, así que sirve de
**fuente genérica de respaldo**.

**Identidad:** nombre, dirección y *Class of Device* (CoD: audio, periférico, etc.) vienen de
`BluetoothDevice` y del árbol PnP. El VID/PID está en el registro **Device ID** (perfil DI)
y aparece en el Hardware ID del nodo PnP (`BTHENUM\{...}_VID&0002xxxx_PID&xxxx`).

## 4. Receptores USB 2.4 GHz (HID)

Todos aparecen como dispositivos **HID**. La enumeración e identificación es estándar:
- API Win32: `SetupDiGetClassDevs(GUID_DEVINTERFACE_HID)`, `HidD_GetAttributes` (VID/PID/versión),
  `HidD_GetManufacturerString`, `HidD_GetProductString`, `HidP_GetCaps` (Usage Page / Usage:
  `0x01/0x02` mouse, `0x01/0x06` teclado, `0x0C` consumer = típico de headsets).
- Biblioteca multiplataforma: **hidapi** (C, con bindings para .NET, Rust y Dart).
- Notificación de conexión/desconexión: `CM_Register_Notification` o `DeviceWatcher`.

La **batería** depende de la marca:

### 4.1 Logitech — HID++ 2.0 (prioridad alta, es la marca más común)
- Funciona con receptores Unifying, Bolt y Lightspeed, y con Bluetooth en muchos modelos.
- Se pregunta al *Root feature* (`0x0000`) por el índice de la feature de batería y luego se consulta:
  - `0x1000` Battery Level Status (modelos antiguos)
  - `0x1001` Battery Voltage (gaming: se convierte voltaje → %)
  - `0x1004` Unified Battery (modelos recientes: %, nivel y **estado de carga**)
- `0x0005` Device Name/Type da nombre y tipo; el receptor también lista los dispositivos emparejados.
- Referencias abiertas: **Solaar** (Python) y **libratbag**. Ambos documentan el protocolo en detalle.

### 4.2 Razer
- Reportes HID *feature* de 90 bytes con *transaction ID* y CRC. Clase de comando `0x07`:
  `0x80` batería (0–255 → %), `0x84` estado de carga.
- Referencia: **OpenRazer** (Linux, GPL) y **razer-battery-tray** (proyectos comunitarios para Windows).
- Cada modelo tiene su PID y a veces su propio transaction ID, así que se necesita una tabla por modelo.

### 4.3 Corsair
- Opción oficial: **iCUE SDK** (incluye nivel de batería y estado de carga). Solo funciona si iCUE está instalado y abierto.
- Opción directa: protocolo HID propietario (documentado parcialmente por OpenLinkHub / ckb-next). Más frágil.

### 4.4 Headsets (SteelSeries, HyperX, Logitech G, Corsair, Roccat, Audeze, etc.)
- **HeadsetControl** (proyecto abierto en C, multiplataforma) ya implementa la batería de decenas de headsets.
  Sirve como **referencia de protocolos** o, al principio, como **binario externo** que se invoca
  (`headsetcontrol -b -o json`). Hay que revisar su licencia (GPL) antes de incluirlo en la app.

### 4.5 Genéricos
Los combos baratos (chips Sino Wealth, Telink, Holtek, Beken) en general **no informan la batería**
por el dongle. Se detectan y se muestran como "Genérico — batería no disponible".

### 4.6 Convivencia con el software oficial
G HUB, Synapse, iCUE y SteelSeries GG también abren estos HID. La lectura funciona casi siempre,
pero con algunos modelos hay que evitar consultar con mucha frecuencia (intervalos de 30 a 60 s)
para no causar conflictos. Esto se valida en el prototipo.

---

## 5. Identificar la marca y saber si es genérica

Hay que combinar varias señales, de mayor a menor confianza:

1. **VID** (USB o Bluetooth DI/PnP ID), comparado con un catálogo propio de marcas conocidas:

   | Marca | VID USB |
   |---|---|
   | Logitech | `0x046D` |
   | Razer | `0x1532` |
   | Corsair | `0x1B1C` |
   | SteelSeries | `0x1038` |
   | HyperX (Kingston / HP) | `0x0951` / `0x03F0` |
   | Microsoft | `0x045E` |
   | Sony | `0x054C` |
   | Apple | `0x05AC` |
   | ASUS (ROG) | `0x0B05` |
   | Samsung | `0x04E8` |
   | Jabra (GN) | `0x0B0E` |
   | EPOS / Sennheiser | `0x1395` |

   *(Al construir el catálogo hay que verificar cada VID contra `usb.ids`.)*

2. **VID de fabricante de chips**, que indica un posible genérico o marca blanca:
   Sino Wealth `0x258A`, Holtek `0x04D9`, China Resource Semico `0x1A2C`, Areson `0x25A7`,
   Telink `0x248A`, entre otros.
   Ojo: algunas marcas reales (por ejemplo Glorious o Redragon) usan el VID del chip, así que se
   combina con el **nombre del producto** antes de decidir.
3. **Company Identifier de Bluetooth SIG** (en datos del fabricante en BLE).
4. **Cadenas de fabricante y producto** (HID o DIS), con normalización ("Logitech", "LOGI", etc.).
5. Si nada coincide → **"Genérico / desconocido"**.

Fuentes de datos: `usb.ids` (linux-usb.org, de dominio público y abierto), la lista *Assigned Numbers* de
Bluetooth SIG (company identifiers) y un archivo `brands.json` propio con: nombre de la marca, VIDs,
patrones de nombre, logo y **URL del software oficial** (G HUB, Synapse, iCUE, SteelSeries GG,
NGENUITY, Armoury Crate, Sony Headphones Connect, etc.).

## 6. Mostrar datos en la barra de tareas (Windows 11)

Windows 11 **eliminó las *deskbands*** (barras de herramientas propias en la barra de tareas).
Opciones reales:

| Opción | Descripción | Veredicto |
|---|---|---|
| **Iconos en la bandeja del sistema** (`Shell_NotifyIcon`) | Un icono por dispositivo "fijado", dibujado en tiempo real con el % y un color según el nivel. Tooltip con detalle y un *flyout* propio al hacer clic. | **Recomendado.** Es lo que usan las apps de este tipo |
| *Flyout* propio anclado a la bandeja | Ventana compacta sin bordes, con estilo gamer, que aparece encima del icono | Recomendado, como complemento del anterior |
| Overlay en el botón de la app | `ITaskbarList3::SetOverlayIcon` / barra de progreso en el botón de la app | Útil pero limitado (un solo valor) |
| Widget de Windows 11 | *Widget provider* con Windows App SDK + Adaptive Cards | Opcional en fases posteriores |
| Ventana superpuesta sobre la barra | Ventana *topmost* posicionada sobre la barra de tareas | Frágil (cambios de DPI, barras auto-ocultas, varios monitores). Mejor evitarla |

## 7. Lo que conviene validar primero (riesgos)

1. Lectura GATT de batería en ratones y teclados BLE (HID over GATT) sin permisos de administrador.
2. HID++ en un receptor Logitech mientras G HUB está abierto.
3. Iconos de bandeja con texto nítido en 100 %, 125 % y 150 % de DPI.
4. Que la detección de genéricos no confunda marcas reales que usan VIDs de chip.

## 8. Nota sobre "compatibilidad con iOS"

iOS **no permite** a una app leer la batería de periféricos ajenos (ni acceso HID genérico ni
lectura de dispositivos BT emparejados por el sistema). Si la idea es llevar la app a **macOS**
(escritorio de Apple), eso sí es viable: IOKit/IOHIDManager para HID y CoreBluetooth para BLE.
La arquitectura propuesta deja la puerta abierta a macOS.

---

## 9. Resultados reales de la Fase 0 (PC de desarrollo, 2026-11-24)

Salida de `tools/BatteryStats.Diagnostics`:

| Dispositivo | Conexión | Método que funcionó | Batería | Marca detectada |
|---|---|---|---|---|
| MINISO-S99 | BT clásico | Propiedad PnP `{104EA319…} 2` | Sí | Genérico (chip Jieli, company ID `05D6`) |
| TWS-T | BT clásico | Propiedad PnP | Sí | Genérico (chip Jieli) |
| Redmi Buds 5 | BT clásico | Propiedad PnP | Sí | Xiaomi (por nombre) |
| SADES K2 | BLE | Propiedad PnP | Sí | SADES (por nombre) |
| G502 LIGHTSPEED (receptor `046D:C539`) | USB 2.4 GHz | **HID++ 2.0**, índice 1, feature `0x1001` (voltaje) | Sí (estimado por voltaje) | Logitech (VID) |
| Gaming KB `258A:0150` | USB | Solo identificación HID | No aplica | Genérico (Sino Wealth) |
| USB-HID Keyboard `0414:8105` | USB | Solo identificación HID | No aplica | No reconocida |

Lo que se aprendió:
- **La propiedad PnP es la fuente más rentable**: cubrió el 100 % de los dispositivos Bluetooth probados, incluido el BLE.
- La lectura GATT directa devolvió 0 dispositivos: Windows retiene el Battery Service del SADES K2 (HID over GATT).
  Se mantiene como fuente secundaria, útil para el estado de carga en dispositivos que lo expongan.
- El fabricante PnP (`DEVPKEY_Device_Manufacturer`) es el **autor del driver** ("Microsoft"), no la marca. No se usa.
- En BT clásico, el nodo con batería es el del perfil manos libres: el nombre trae el sufijo "Hands-Free AG", que se limpia.
- Los teclados gaming exponen también una colección HID de mouse: para HID el **nombre** decide el tipo antes que los *usages*.
- El company ID `05D6` (Zhuhai Jieli) identifica auriculares TWS genéricos. Se agregó la lista `btChipVendors`.
- Hay que excluir los HID internos (touchpad I2C del portátil).

### HID++ en la práctica (implementado en `Providers.Windows/Logitech`)
- Se abre la colección HID "long" (reporte `0x11`, 20 bytes, usage page `0xFF00`) del VID `046D` y se usa solo HID++ 2.0.
- Índices que se prueban: `0xFF` (dispositivo directo por Bluetooth o cable) y `1..6` (dispositivos detrás de un receptor).
  Las ranuras vacías y los dispositivos dormidos no responden: se descartan por *timeout* (300 ms).
- Batería, por orden de preferencia: `0x1004` Unified Battery (% y carga) → `0x1001` voltaje (curva Li-Po, **estimado**) → `0x1000` Battery Status.
- Nombre y tipo salen de la feature `0x0005`. El receptor (tipo 7) se ignora como dispositivo.
- Las respuestas se filtran por *software ID* para no mezclarlas con las de G HUB u Options+.
- El escaneo tarda ~2 s con un receptor Lightspeed (la mayoría es la espera por ranuras vacías). Es aceptable con sondeo cada 60 s.

### SADES K2 por receptor 2.4G (`258A:0150`, chip SINOWEALTH) — 2026-11-24
Inspección de solo lectura (`--hid-dump 258A:0150 --feature --listen 12`):
- El receptor solo se identifica como "Gaming KB" / "SINOWEALTH": **no hay forma estándar de saber que es SADES**.
- Colecciones de fabricante: `FF02:0002` (entrada y salida, reporte `0x13` de 20 B, probable canal de comandos),
  `FF02:0001` (entrada, reporte `0x03` de 4 B, posible canal de eventos), y tres *feature reports*
  (`0x05` → `4C 00 54 00 48 00`, `0x0A` → `06 A0 00 8D 30 E0 4C 00`, `0x06` de 1032 B, que da error al leerlo).
- En 12 s no llegó ningún reporte espontáneo. La batería probablemente requiere un comando propietario por `0x13`.
  **No se envían comandos a ciegas**: el siguiente paso es escuchar el canal de eventos mientras se conecta o
  desconecta el cable de carga, o capturar con USBPcap lo que hace el software oficial de SADES.
- El mismo teclado por Bluetooth se presenta como `046D:B35A` (VID de Logitech copiado); por eso la marca usa el nombre.

### Hardware interno
- El teclado del portátil (`0414:8105`, "USB-HID Keyboard", GIGABYTE X15) va por USB interno. Todo dispositivo con
  ContainerId `00000000-0000-0000-ffff-ffffffffffff` (el propio PC) se excluye.

**Prueba de escucha (120 s, cable de carga conectado/desconectado y combinación de teclas):**
- Solo llegaron 2 reportes idénticos a los ~93 s, por el canal de comandos (`col01`, reporte `0x13`):
  `13 0A 01 00 04 02 01 00 … 00 25`.
- El último byte es una **suma de verificación**: `0x13+0x0A+0x01+0x00+0x04+0x02+0x01 = 0x25`.
  Formato probable de trama: `[0x13, comando, datos…, checksum = suma de bytes & 0xFF]`.
- Los datos `01 00 04 02 01` no se parecen a un porcentaje. Parece un evento de estado (modo, capa Fn…).
- Conclusión: el receptor **no envía la batería por sí solo**. Para leerla hay que conocer el comando que usa
  el software oficial (captura con USBPcap).

**Segunda escucha (90 s), pulsando la combinación de batería con y sin cable:**

| t | Evento | Trama `0x13` |
|---|---|---|
| 70,4 s | combinación | `13 0A 01 00 04 02 00 … 24` |
| 72,3 s | **aparece `258A:019D` "SADES Skyblade 97"** (el teclado por cable USB) | — |
| 82,4 s | desaparece `258A:019D` | — |
| 84,8 s / 85,7 s | combinación | `13 0A 01 00 04 02 01 … 25` |
| (1ª prueba, 93 s, con cable) | combinación | `13 0A 01 00 04 02 01 … 25` |

Hipótesis (pendiente de confirmar):
- Byte 6 (`00`/`01`) = **cargando**. **Confirmado:** a los 85 s el cable seguía conectado → `01`; a los 70 s, sin cable → `00`.
  `019D` desaparece a los 82 s con el cable aún puesto: el teclado se presenta un momento por cable y luego sigue en 2.4G mientras carga.
- Byte 4 (`04`) = **nivel de batería en escalones** (sin confirmar). No cambió en ninguna muestra; hace falta probar con la batería más baja.
- El teclado solo envía esta trama al pulsar la combinación. Para leerla sin intervención hay que descubrir el comando que la pide.
- Byte 5 (`02`) = modo de conexión (¿2 = 2.4 GHz?).
- Al conectar el cable, el teclado se presenta como `258A:019D` con su **nombre real, "SADES Skyblade 97"**.
  Ese nombre sirve para identificar la marca. El receptor solo dice "Gaming KB".

**Captura USB del software oficial (USBPcap + tshark, 2026-11-24):**
- El software "SADES SKYBLADE 97" v2.0 tiene `ShowPower=0` en `Dev\kb\KB.ini`. Se probó una copia con `ShowPower=1`.
- Por receptor 2.4G (`0150`): el software **no detectó** el teclado y no hubo comandos.
- Por cable (`019D`, concentrador 2): el software **detectó** el teclado, pero en 45 s no hubo **ningún** intercambio de
  datos (ni GET_DESCRIPTOR). Se verificó que la captura de ese concentrador sí registra tráfico, generando lecturas
  propias con `--hid-dump`.
- Conclusión: el software oficial **no consulta la batería** de este modelo. No hay comando que copiar. La única fuente
  conocida es la trama `0x13 0A` que el teclado envía al pulsar la combinación de batería.

**Implementado: modo "último estado" (`Providers.Windows/SinoWealth`):**
- `SinoWealthListener` escucha en segundo plano, **solo lectura**, la colección `FF02:0002` de los receptores conocidos
  (`258A:0150` → "SADES Skyblade 97"). Valida la trama (`13 0A 01 …`, suma) y guarda el último estado en
  `%APPDATA%\BatteryStats\sinowealth-status.json`.
- `SadesProvider` nombra el receptor ("Gaming KB" → "SADES Skyblade 97"), lo marca como teclado y publica
  `RawLevel` (nunca un %), el estado de carga y la hora (`IsLive = false`). La app se refresca en cuanto llega un estado.
- Verificado en vivo: al pulsar la combinación llegó `nivel 4, cargando` y la tarjeta lo mostró.

### Dispositivos virtuales
- G HUB crea "Logitech G HUB Virtual Keyboard" (`046D:C232`, padre `LGHUBDevice\…` bajo `ROOT\SYSTEM`).
  Regla general: un HID solo se muestra si su padre está en un bus físico (`USB\`, `BTHENUM\`, `BTHLEDEVICE\`, `BTHLE\`).

**Corrección (tercera escucha, 90 s):** la combinación de batería **no** genera la trama (3 pulsaciones sin respuesta).
La trama `13 0A` llega al **(re)conectarse el teclado al receptor**:
- al conectar el cable: `… 04 02 00` (todavía "sin cable"), seguida de `13 07 01 00 01 … 1C` (comando 0x07,
  probable aviso de cambio a modo cable) y de la aparición de `019D`;
- al volver a 2.4G con el cable puesto: `… 04 02 01` (cargando).
Consecuencia: el estado de carga guardado puede quedar desfasado (la trama al enchufar aún dice "sin cable").
El comando `0x07` (byte 4 = 01 ¿modo cable?) podría servir para corregirlo, pero con una sola muestra no se usa todavía.

**Conclusión final para el SADES Skyblade 97 por 2.4G (descartado el modo "último estado"):**
- El teclado mostraba **6** en sus luces al pulsar la combinación mientras la trama decía `04`: **el byte 4 no es la batería**.
- La trama `13 0A` solo llega en algunas reconexiones (en una escucha de 60 s no llegó ni al conectar ni al quitar el
  cable) y su indicador de carga queda desfasado: al quitar el cable no se envía nada.
- El software oficial tampoco consulta la batería de este modelo.
- **El teclado no envía su batería al PC por 2.4G.** La app solo le da nombre y marca ("SADES Skyblade 97") e indica
  que se mire en el propio teclado. Por Bluetooth, la batería sí llega vía la propiedad PnP de Windows.
- Se eliminó el escuchador en segundo plano. `--hid-dump` sigue disponible para investigar otros modelos.

**SADES K2 por Bluetooth LE — batería directa descartada:** la lectura GATT `0x2A19` devuelve siempre 100 %, mientras
Windows (propiedad PnP) indicaba 62–63 % y el teclado mostraba 6 (de 10) al pulsar la combinación. Justo después de
conectarse, Windows tarda en tener su valor y el 100 % se colaba en la app. `BleGattProvider` ya no aporta batería:
solo identidad (Appearance y PnP ID). La batería de BLE viene únicamente de la propiedad PnP de Windows.

## 10. Razer (implementado como EXPERIMENTAL, 2026-11-24)

Sin hardware Razer disponible, se implementó el protocolo tal como lo documenta OpenRazer, **desactivado por defecto**
(Ajustes → Experimental, o `--razer` en el diagnóstico):

- Interfaz de control: la colección HID del VID `1532` con feature report de 91 bytes (ID `0x00` + 90).
- Trama: `[estado][transaction id][2 B restantes][protocolo][tamaño][clase][comando][80 B args][CRC][reservado]`,
  CRC = XOR de los bytes 2..87.
- Solo consultas de **lectura**: clase `0x07`, comando `0x80` (nivel 0–255 → %) y `0x84` (cargando 0/1).
- Transaction id según la familia de modelos: se prueban `0x1F`, `0x3F` y `0xFF` y se recuerda el que respondió.
- Estado `0x01` (ocupado) → reintento (5 × 25 ms); cualquier otro distinto de `0x02` → sin batería.
- Probado solo con un dispositivo simulado (`RazerTests`). **Pendiente:** verificar con un Razer real (el informe de
  diagnóstico con la opción activada sirve para confirmarlo).

Headsets (SteelSeries, HyperX…): cada modelo tiene su propio protocolo (ver HeadsetControl). Sin hardware para probar
no se implementan: enviar comandos a ciegas a muchos modelos distintos tiene más riesgo que beneficio.
