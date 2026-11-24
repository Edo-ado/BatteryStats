# 03 — Plan de desarrollo

Supuesto: stack **C# / .NET 9 + Avalonia** y monolito modular (ver `02-arquitectura.md`).
Cada fase termina con algo usable y verificable.

## Fase 0 — Prototipos de validación (riesgos técnicos)
Objetivo: confirmar con **tus dispositivos reales** qué funciona antes de diseñar la interfaz.
- [x] Inventario: listar tus periféricos (marca, modelo, tipo de conexión).
- [x] Prototipo de consola 1: enumerar HID (VID/PID, fabricante, producto, usage).
- [x] Prototipo de consola 2: enumerar Bluetooth y leer la propiedad PnP de batería `{104EA319…} 2`.
- [x] Prototipo de consola 3: leer GATT `0x180F/0x2A19` en un dispositivo BLE.
- [x] Si tienes un Logitech, Razer u otro dongle de marca: prototipo del protocolo correspondiente.
- **Entregable:** una tabla de "dispositivo → método que funcionó", que actualiza `01-investigacion-tecnologias.md`.

## Fase 1 — Núcleo y detección (MVP sin interfaz final)
- [x] Solución .NET con los proyectos Core / Providers.Windows / App / Data y pruebas.
- [x] Modelo de dominio, `IBatteryProvider`, `DeviceRegistry` con deduplicación.
- [x] Proveedores: `PnpBatteryProvider`, `BleGattProvider`, `HidEnumerator`.
- [x] `brands.json` inicial + `BrandClassifier` (conocida / genérica) con pruebas unitarias.
- **Entregable:** la app lista los dispositivos con tipo, marca, batería y estado genérico o de marca.

## Fase 2 — Interfaz principal
- [ ] Sistema de diseño: paleta oscura, un color de acento configurable, una tipografía, colores de estado
      (verde > 50 %, ámbar 20–50 %, rojo < 20 %) y una barra de batería clara.
      Sin emojis: iconografía lineal coherente (por ejemplo Lucide o Fluent icons).
- [x] Panel principal (primera versión): tarjetas por dispositivo (icono del tipo, nombre, marca, %, cargando, conexión).
- [ ] Vista de detalle: VID/PID, firmware si existe, fuente del dato, última actualización y
      botón **"Abrir software oficial"** cuando la marca lo tiene.
- [x] Estados vacíos y "batería no disponible" claros.
- **Entregable:** interfaz completa con datos reales.

## Fase 3 — Barra de tareas y segundo plano
- [x] Icono de bandeja por dispositivo fijado, con el % dibujado y adaptado al DPI.
- [ ] *Flyout* compacto al hacer clic en la bandeja.
- [x] Minimizar a la bandeja y un solo proceso a la vez.
- [ ] Iniciar con Windows (la app ya acepta `--minimized` para arrancar oculta).
- [ ] Notificaciones: batería baja (umbral configurable) y carga completa.
- **Entregable:** la app se puede usar en el día a día.

## Fase 4 — Proveedores de marca (2.4 GHz)
Ordenados según los dispositivos que tengas o los más populares:
- [x] Logitech HID++ 2.0 (receptores Unifying, Bolt y Lightspeed; batería y carga).
- [x] SADES Skyblade 97 por 2.4G: identificado con nombre y marca. La batería no está disponible: el teclado no la envía al PC (ver doc 01).
- [ ] Razer (tabla de PIDs y transaction IDs).
- [ ] Headsets (SteelSeries, HyperX, etc.) a partir de los protocolos de HeadsetControl.
- [ ] Corsair vía iCUE SDK (opcional).
- [ ] Probar la convivencia con G HUB, Synapse e iCUE abiertos.

## Fase 5 — Pulido y distribución
- [ ] Ajustes: intervalo de sondeo, umbrales, dispositivos fijados, acento.
- [ ] Registros de diagnóstico ("exportar informe del dispositivo" para dar soporte a modelos nuevos).
- [ ] Instalador (MSIX o Inno Setup / Velopack con auto-actualización).
- [ ] Historial de batería (gráfico simple) — opcional.

## Fase 6 — Futuro
- [ ] Widget de Windows 11.
- [ ] Port a macOS (CoreBluetooth + IOHIDManager) reutilizando Core y App.

## Fuera de alcance por ahora
- Batería de dispositivos genéricos 2.4 GHz que no la informan.
- Cambiar la configuración de los periféricos (DPI, RGB): eso lo hace el software oficial.

## Próximo paso inmediato
Fase 0 y 1 completadas (ver resultados en el doc 01, sección 9). Siguiente:
Bandeja lista: un icono por dispositivo fijado con su % dibujado, más el icono de la app (menú y resumen). Siguiente:
1. Completar la Fase 3: *flyout* compacto, iniciar con Windows y avisos de batería baja.
2. Pulir la interfaz de la Fase 2 (vista de detalle, acento configurable).
3. Optimizar HID++: recordar qué índice respondió para no esperar por ranuras vacías en cada escaneo.
