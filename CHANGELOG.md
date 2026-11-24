# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y
[versionado semántico](https://semver.org/lang/es/). Mientras la versión sea 0.x, la app está en desarrollo inicial.

## [0.2.0] - 2026-11-24

### Agregado
- Solo se muestran los dispositivos **conectados ahora**: los Bluetooth emparejados pero apagados se ocultan en la
  ventana y en la bandeja (Windows conserva su último % aunque estén apagados).
- Un receptor Logitech sin ningún dispositivo encendido ya no aparece como un mouse activo.
- **SADES Skyblade 97** por receptor 2.4G: se muestra con su nombre y marca reales (antes "Gaming KB", genérico)
  e indica que la batería se ve en el propio teclado. El teclado no envía su batería al PC por 2.4G.
- Herramientas de investigación: `--hid-dump` (inspección HID de solo lectura y escucha) y
  `tools/capture-sades.ps1` (captura USB con USBPcap). Las capturas quedan fuera de git.

### Cambiado
- Marca: si el nombre indica otra marca distinta de la del VID, gana el nombre (hay periféricos que copian el VID
  de Logitech, como el SADES K2 por Bluetooth).
- La batería por Bluetooth LE viene solo de Windows (la misma de Configuración → Bluetooth). La lectura directa
  se usa solo para identificar el dispositivo.

### Corregido
- El teclado interno del portátil y los dispositivos virtuales (p. ej. el teclado virtual de G HUB) ya no aparecen.
- El SADES K2 por Bluetooth mostraba un 100 % falso justo después de conectarse.

## [0.1.0] - 2026-11-24

### Agregado
- Estructura inicial: Core, proveedores de Windows (PnP, BLE, HID, Logitech HID++), app Avalonia y diagnóstico.
- Lectura de batería de Bluetooth clásico y BLE (propiedad de Windows) y de Logitech por receptor (HID++ 2.0).
- Clasificación de marca conocida o genérica y enlaces al software oficial.
- Iconos en la bandeja del sistema con el % por dispositivo fijado, cierre a la bandeja e instancia única.

[0.2.0]: https://github.com/Edo-ado/BatteryStats/compare/fb10ddc...v0.2.0
[0.1.0]: https://github.com/Edo-ado/BatteryStats/commit/fb10ddc
