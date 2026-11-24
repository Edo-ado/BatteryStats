# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y
[versionado semántico](https://semver.org/lang/es/). Mientras la versión sea 0.x, la app está en desarrollo inicial.

## [0.8.0] - 2026-11-24

### Agregado
- **Historial de batería** en la ficha de cada dispositivo con % real: gráfico de las últimas 24 h o 7 días (línea
  escalonada, huecos donde no hay datos, detalle al pasar el mouse) con mínimo y máximo. Se guarda localmente en
  `%APPDATA%\BatteryStats\history` solo cuando cambia el % o la carga (o cada 15 min) y se conserva 30 días.
- Color de gráfico propio por acento, validado para fondo oscuro (luminosidad, saturación y contraste).

### Corregido
- La ficha de detalle se abre siempre desde arriba.
- Leer y guardar el historial a la vez (ficha abierta durante un escaneo) ya no puede perder una lectura.

## [0.7.0] - 2026-11-24

### Agregado
- **Batería de periféricos Razer (experimental)**: protocolo documentado por OpenRazer, **desactivado por defecto**
  (Ajustes → Experimental). Solo consulta el nivel de batería y si está cargando; nunca cambia la configuración.
  No verificado con un dispositivo real.
- Diagnóstico: `--razer` activa el proveedor experimental.

## [0.6.0] - 2026-11-24

### Agregado
- **Instalador** (`BatteryStats-win-Setup.exe`, ~30 MB, con Velopack): sin administrador, .NET incluido y recortado,
  acceso directo en el menú Inicio y desinstalación desde Configuración → Aplicaciones. Al desinstalar quita su
  entrada de "Iniciar con Windows" (solo si es la de la copia instalada) y conserva la configuración.
- **Icono de la aplicación** (ejecutable, ventana, instalador y menú Inicio).
- `tools/build-installer.ps1` para generar el instalador.

### Corregido
- El catálogo de marcas y `settings.json` usan serializadores JSON generados: necesarios para la versión recortada
  (antes se cerraba al arrancar y podía reiniciar la configuración).
- La pantalla de ajustes se abre siempre desde arriba.

## [0.5.0] - 2026-11-24

### Agregado
- **Pantalla de ajustes** (botón con icono junto a "Actualizar"): avisos de batería, umbral de batería baja
  (5–50 %), intervalo de lectura (30 s, 1, 2 o 5 min), iniciar con Windows y color de acento. Todo se aplica al
  momento y queda sincronizado con el menú de la bandeja.
- **Exportar informe de diagnóstico** (en Ajustes → Soporte): guarda en `Documentos\BatteryStats` un texto con qué
  detectó cada fuente, para dar soporte a dispositivos nuevos.

### Cambiado
- Los controles estándar (interruptores, deslizadores, desplegables) usan el color de acento en vez del azul de Windows.
- **Menos memoria y CPU** (medido, ver `docs/04-recursos.md`): dibujo por software por defecto (la interfaz se ve
  igual), la identidad de los dispositivos Bluetooth LE se lee una sola vez y la batería de Windows se pide solo a los
  nodos Bluetooth. RAM privada: 138 → 38 MB con la ventana abierta y 86 → 29 MB oculta; CPU media −35 %.

### Corregido
- Abrir otra copia de la app (p. ej. una compilación de prueba) ya no reescribe la ruta de "Iniciar con Windows";
  solo se corrige si el ejecutable registrado ya no existe.

## [0.4.1] - 2026-11-24

### Cambiado
- **Lectura de Logitech ~30 veces más rápida** tras el primer escaneo: se recuerda en qué ranura del receptor respondió
  cada dispositivo y solo se pregunta ahí (de ~2.200 ms a ~75 ms con un receptor Lightspeed). Cada 5 minutos se
  hace un barrido completo para descubrir dispositivos nuevos; si el mouse duerme, no se fuerza el barrido.
- Diagnóstico: `--repeat N` para medir varios escaneos seguidos en el mismo proceso.

## [0.4.0] - 2026-11-24

### Agregado
- **Iconos lineales por tipo** de dispositivo (mouse, teclado, auriculares, parlante, control, otro) en las tarjetas,
  los paneles de la bandeja y la ficha, en el color de acento. Sin emojis.
- **Color de acento configurable** desde el menú de la bandeja ("Color de acento": verde neón, cian, violeta, ámbar,
  rosa). Se aplica al instante (también al icono de la app) y se guarda.
- **Ficha de detalle** al hacer clic en una tarjeta: tipo, conexión, marca y cómo se identificó, VID:PID, dirección
  Bluetooth, estado de carga, fuente de la batería, última lectura, qué fuentes lo detectaron y software oficial.
  Se actualiza con cada escaneo y avisa si el dispositivo se desconecta.

## [0.3.0] - 2026-11-24

### Agregado
- **Panel compacto** al hacer clic en el icono de la app en la bandeja: batería de cada dispositivo conectado, con
  accesos a "Abrir BatteryStats" y "Actualizar". Se cierra al hacer clic fuera.
- **Panel de un dispositivo** al hacer clic en su icono de la bandeja: solo la información de ese dispositivo, sin
  botones, con una lectura nueva al abrirse ("Actualizando…" → "Actualizado a las HH:mm:ss").
- **Avisos de batería baja** (por defecto al 20 %) y **carga completa**, en una ventana propia junto a la bandeja que
  no roba el foco. Avisan una vez por cruce y se pueden desactivar desde el menú de la bandeja.
- **Iniciar con Windows**: casilla en el menú de la bandeja (solo para el usuario actual, arranca oculta).

### Corregido
- Las casillas del menú de la bandeja guardan su propio estado (no dependen de cómo el menú nativo marque la casilla).
- El umbral de batería baja de `settings.json` se acota entre 5 y 95 %.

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

[0.8.0]: https://github.com/Edo-ado/BatteryStats/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/Edo-ado/BatteryStats/compare/v0.6.0...v0.7.0
[0.6.0]: https://github.com/Edo-ado/BatteryStats/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/Edo-ado/BatteryStats/compare/v0.4.1...v0.5.0
[0.4.1]: https://github.com/Edo-ado/BatteryStats/compare/v0.4.0...v0.4.1
[0.4.0]: https://github.com/Edo-ado/BatteryStats/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/Edo-ado/BatteryStats/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/Edo-ado/BatteryStats/compare/fb10ddc...v0.2.0
[0.1.0]: https://github.com/Edo-ado/BatteryStats/commit/fb10ddc
