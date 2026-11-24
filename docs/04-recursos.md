# 04 — Consumo de recursos

Mediciones reales en el PC de desarrollo (Windows 11, 16 núcleos lógicos, 2 monitores), con la compilación
**Release** publicada para `win-x64` (la que se distribuiría), el 2026-11-24, versión 0.4.1 + rama `fase-5-ajustes`.
Dispositivos presentes: G502 LIGHTSPEED (receptor Logitech), SADES K2 por Bluetooth LE y 3 auriculares Bluetooth
emparejados pero apagados. Intervalo de lectura: **30 s**.

## 1. Requisitos

| Requisito | Valor |
|---|---|
| Sistema | Windows 10 1809 (build 17763) o posterior, x64 |
| Runtime | **.NET 9** (`Microsoft.NETCore.App`); no hace falta el "Desktop Runtime" (la interfaz es Avalonia, no WPF/WinForms) |
| Permisos | Usuario normal; **no** requiere administrador (el inicio con Windows usa `HKCU`) |
| Hardware | Adaptador Bluetooth opcional (sin él, solo se ven los dispositivos USB / 2.4 GHz) |
| Red | Ninguna. La app no se conecta a Internet |

## 2. Almacenamiento

| Variante | Tamaño | Notas |
|---|---|---|
| Publicación `win-x64`, necesita .NET 9 instalado | **50,1 MB** (38 archivos) | La que usaría un instalador ligero |
| Publicación autocontenida `win-x64` (sin .NET instalado) | **≈ 124 MB** (estimado) | 50,1 MB + runtime de .NET 9 (74,0 MB); no se publicó para no descargar el paquete del runtime |
| Publicación sin indicar plataforma | 148,8 MB | Incluye librerías nativas de Linux, macOS, ARM y x86 que no se usan: **no distribuir así** |
| Carpeta `bin\Debug` de desarrollo | 148,8 MB | Mismo motivo |
| Datos del usuario (`%APPDATA%\BatteryStats`) | **< 1 KB** | `settings.json` |
| Historial de batería (`%APPDATA%\BatteryStats\history`) | ~0,5–2 KB por dispositivo y día | Solo al cambiar el % o la carga, o cada 15 min; 30 días máximo |
| Informes de diagnóstico (`Documentos\BatteryStats`) | ~2–5 KB cada uno | Solo si se exportan |

Desglose de los 50,1 MB:

| Componente | MB | Para qué |
|---|---|---|
| `Microsoft.Windows.SDK.NET.dll` | **23,7** | Proyección de **todas** las APIs de Windows; la app solo usa Bluetooth y enumeración de dispositivos |
| SkiaSharp (`libSkiaSharp.dll`) | 9,0 | Motor de dibujo de Avalonia |
| ANGLE (`av_libglesv2.dll`) | 5,2 | Dibujo por GPU (Direct3D) |
| Avalonia (varias DLL) | ~6,5 | Interfaz |
| Fuente Inter | 1,8 | Tipografía |
| HarfBuzz | 1,7 | Composición de texto |
| Código propio (BatteryStats.*) | 0,5 | |
| HidSharp, CommunityToolkit, otros | ~1,5 | |

## 3. Memoria RAM

Muestreo cada 2 s durante 90 s (≈ 3 escaneos). *Working set* = RAM física en uso, incluidas páginas de DLL
compartidas con otros procesos. *Privada* = memoria propia de la app (la que de verdad "cuesta").

| Modo | Working set (media) | Privada (media) | Privada (máx.) |
|---|---|---|---|
| Ventana visible · dibujo por **GPU** (actual) | 166 MB | **138 MB** | 153 MB |
| Ventana visible · dibujo por **software** | 128 MB | **44 MB** | 50 MB |
| Oculta en la bandeja · **GPU** (actual) | 139 MB | **86 MB** | 91 MB |
| Oculta en la bandeja · **software** | 105 MB | **33 MB** | 39 MB |
| Solo escaneo, sin interfaz (herramienta de diagnóstico) | 74 MB | 26 MB | 31 MB |

Conclusiones:
- **El dibujo por GPU es el mayor consumidor**: ~95 MB de memoria privada con la ventana abierta y ~53 MB oculta.
  Con dibujo por software la interfaz se ve **idéntica** (0,05 % de píxeles distintos, por suavizado) porque es una
  interfaz estática, sin animaciones pesadas.
- El escaneo de dispositivos y el runtime de .NET suponen unos **26–31 MB** privados; la interfaz Avalonia sin GPU, ~10–20 MB más.
- La memoria se estabiliza en los primeros segundos y **no crece** con los escaneos (sin fugas en 90–150 s).

## 4. CPU

| Momento | Consumo |
|---|---|
| Reposo entre escaneos | 2–5 % de **un** núcleo (≈ 0,2 % del total en 16 núcleos) |
| Durante un escaneo | Picos de 30–130 % de un núcleo durante 2–6 s (varios hilos) |
| Media con intervalo de 30 s | 7–12 % de un núcleo (≈ 0,5–0,8 % del total) |
| Arranque | Pico de ~100 % de un núcleo durante ~6 s (carga y primer escaneo) |

Coste de cada escaneo por fuente (tiempo de reloj, una vez conocidos los dispositivos):

| Fuente | ms | Observación |
|---|---|---|
| BLE GATT (identidad) | 500–750 | Se conecta en **cada** escaneo a cada dispositivo BLE para leer un identificador que no cambia |
| PnP (batería de Windows) | 630–670 | Enumera **todos** los nodos de dispositivo del sistema y filtra después |
| Logitech HID++ | 60–300 | Tras la v0.4.1 (ranuras recordadas); el barrido completo cada 5 min tarda ~2,2 s |
| HID | ~25 | |

## 5. Después de las optimizaciones 1–3 (aplicadas)

Mismo método, compilación Release `win-x64` con los cambios aplicados:

| Modo | RAM privada antes | **Ahora** | Working set antes | Ahora | CPU media antes | **Ahora** |
|---|---|---|---|---|---|---|
| Ventana visible | 138 MB | **38 MB** (−72 %) | 166 MB | 117 MB | 12,3 % de un núcleo | **7,8 %** |
| Oculta en la bandeja | 86 MB | **29 MB** (−66 %) | 139 MB | 101 MB | 8,0 % de un núcleo | **5,3 %** |

Hilos: 61 → 19. Handles: ~890 → ~550–610.

| Fuente (por escaneo) | Antes | Ahora |
|---|---|---|
| BLE GATT (identidad) | 500–750 ms | **32–47 ms** (identidad recordada) |
| PnP (batería de Windows) | 630–670 ms | **157–171 ms** (solo nodos `BTH*`) |

Se comprobó que se detectan los mismos dispositivos con la misma batería.

## 6. Recomendaciones (por impacto)

| # | Cambio | Ahorro esperado | Riesgo |
|---|---|---|---|
| 1 | ✔ **Dibujo por software por defecto** (`--gpu-render` vuelve a la GPU para comparar) | **−100 MB** privados con ventana, **−57 MB** oculta | Bajo: se verificó que se ve igual |
| 2 | ✔ Recordar la identidad BLE por dispositivo (leerla una sola vez) | −0,5–0,7 s y CPU por escaneo | Bajo |
| 3 | ✔ PnP: pedir a Windows solo los nodos Bluetooth (con vuelta a la consulta completa si falla) | −0,5 s y CPU por escaneo | Bajo: validado, mismos dispositivos |
| 4 | Recortar `Microsoft.Windows.SDK.NET` (publicación *trimmed*) | ~−20 MB en disco | Medio: el recorte puede romper código que use reflexión; requiere pruebas |
| 5 | Instalador con la variante que necesita .NET 9, y oferta de instalarlo si falta | 50 MB frente a 124 MB | Bajo |
| — | Intervalo de 60 s en vez de 30 s | La mitad de CPU media | Decisión del usuario (ajuste ya disponible) |

## 7. Instalador (Velopack, .NET incluido y recortado)

| | Tamaño |
|---|---|
| Publicación autocontenida sin recortar | 124,7 MB |
| **Publicación autocontenida recortada** (`TrimMode=partial`) | **47,1 MB** (`Microsoft.Windows.SDK.NET.dll`: 23,7 → 0,2 MB) |
| **`BatteryStats-win-Setup.exe`** | **30,0 MB** |
| Instalada en `%LocalAppData%\BatteryStats` | 75,2 MB (app + `Update.exe` + paquete) |

Verificación del recorte: la herramienta de diagnóstico publicada recortada y sin recortar detecta **exactamente los
mismos datos** (Logitech HID++, BLE, PnP, HID, SADES); la app recortada se probó en lista, ficha y ajustes, y se hizo
el ciclo real instalar → abrir → desinstalar. El recorte desactiva el JSON por reflexión: el catálogo de marcas y
`settings.json` pasaron a serializadores generados (sin ellos la app se cerraba al arrancar y, peor, habría
reiniciado la configuración). HidSharp se conserva entero (`TrimmerRootAssembly`).

## 8. Notas de método

- Se usó la compilación Release `win-x64` publicada, no la de depuración.
- En una primera tanda, el script de muestreo no pasaba los argumentos a la app (`$Args` es una variable reservada
  de PowerShell): las cifras de "oculta" y "software" salían iguales a las de "visible con GPU". Se corrigió y se
  repitieron todas las mediciones; las tablas de arriba son las corregidas.
- Efecto secundario detectado: al abrir la copia de medición, la app reescribía la ruta de "Iniciar con Windows" hacia
  esa copia. Se restauró la entrada y se corrigió el código: ahora solo se corrige la ruta si el ejecutable registrado
  ya no existe.
