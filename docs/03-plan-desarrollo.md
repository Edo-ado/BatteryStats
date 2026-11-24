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
- [x] Sistema de diseño: paleta oscura, un color de acento configurable, una tipografía, colores de estado
      (verde > 50 %, ámbar 20–50 %, rojo < 20 %) y una barra de batería clara.
      Sin emojis: iconografía lineal propia por tipo (Theme/DeviceIcons). Acento: 5 colores desde el menú de la bandeja.
- [x] Panel principal (primera versión): tarjetas por dispositivo (icono del tipo, nombre, marca, %, cargando, conexión).
- [x] Vista de detalle (clic en una tarjeta): VID/PID, dirección BT, marca y por qué, fuente del dato, última lectura y
      botón **"Abrir software oficial"** cuando la marca lo tiene.
- [x] Estados vacíos y "batería no disponible" claros.
- **Entregable:** interfaz completa con datos reales.

## Fase 3 — Barra de tareas y segundo plano
- [x] Icono de bandeja por dispositivo fijado, con el % dibujado y adaptado al DPI.
- [x] *Flyout* compacto: el icono de la app abre el panel completo; el icono de un dispositivo, solo ese dispositivo con lectura nueva al abrir.
- [x] Minimizar a la bandeja y un solo proceso a la vez.
- [x] Iniciar con Windows (casilla en el menú de la bandeja; entrada HKCU\…\Run con `--minimized`).
- [x] Avisos: batería baja (umbral en `settings.json`, 20 % por defecto) y carga completa; casilla para desactivarlos.
- **Entregable:** la app se puede usar en el día a día.

## Fase 4 — Proveedores de marca (2.4 GHz)
Ordenados según los dispositivos que tengas o los más populares:
- [x] Logitech HID++ 2.0 (receptores Unifying, Bolt y Lightspeed; batería y carga).
- [x] SADES Skyblade 97 por 2.4G: identificado con nombre y marca. La batería no está disponible: el teclado no la envía al PC (ver doc 01).
- [x] Razer EXPERIMENTAL (protocolo de OpenRazer, desactivado por defecto; pendiente de verificar con hardware real).
- [ ] Headsets (SteelSeries, HyperX, etc.): en espera de hardware para probar (un protocolo por modelo).
- [ ] Corsair vía iCUE SDK (opcional).
- [ ] Probar la convivencia con G HUB, Synapse e iCUE abiertos.

## Fase 5 — Pulido y distribución
- [x] Ajustes: intervalo de lectura, umbral de batería baja, avisos, inicio con Windows y acento (sincronizados con la bandeja).
- [x] Informe de diagnóstico exportable desde Ajustes → Soporte (`Documentos\BatteryStats`).
- [x] Instalador con Velopack (`tools/build-installer.ps1`): .NET incluido y recortado, ~30 MB, sin administrador.
      Sin actualizaciones automáticas mientras el repositorio sea privado.
- [x] Historial de batería: gráfico de 24 h / 7 días en la ficha (`BatteryHistoryStore`, `BatteryHistoryChart`).

## Fase 6 — Futuro
- [ ] Widget de Windows 11.
- [ ] Port a macOS (CoreBluetooth + IOHIDManager) reutilizando Core y App.

## Fuera de alcance por ahora
- Batería de dispositivos genéricos 2.4 GHz que no la informan.
- Cambiar la configuración de los periféricos (DPI, RGB): eso lo hace el software oficial.

## Próximo paso inmediato
Fases 0–3 y 5 completas (el historial de batería queda opcional); Fase 4 con Logitech y SADES. Siguiente:
1. Verificar Razer con un dispositivo real y quitarle la etiqueta de experimental.
2. Headsets cuando haya hardware para probar.
3. Opcional: actualizaciones automáticas (si las releases pasan a ser públicas).
