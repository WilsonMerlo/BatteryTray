# BatteryTray

App de bandeja para Windows 11 que muestra en un solo lugar la batería de todos los
periféricos inalámbricos: mouse, teclado, auriculares, AirPods y mandos.

- C# / .NET 8 (`net8.0-windows10.0.19041.0`, para usar las APIs WinRT de Bluetooth y Gaming.Input)
- Sin drivers, sin permisos de administrador y sin interferir con Razer Synapse.

![Ventana de BatteryTray en tema oscuro y claro](docs/preview.png)

## Descargar

En [Releases](../../releases) está `BatteryTray.exe`: un solo archivo, no hace falta instalar .NET ni
ser administrador. Abrilo desde donde lo descargaste y te ofrece instalarse: se copia a
`%LocalAppData%\Programs\BatteryTray`, se activa "Iniciar con Windows" y queda el ícono en la bandeja.
Abrir una versión más nueva de la misma forma actualiza la instalada. Sin preguntar: `BatteryTray.exe --instalar`.

Después de formatear alcanza con eso: los dispositivos se detectan solos en cualquier puerto USB
(se identifican por modelo, no por puerto) y la configuración se crea de nuevo.

Si un dispositivo no aparece, ver [docs/dispositivos-nuevos.md](docs/dispositivos-nuevos.md) y usar `BatteryTray.Diag.exe` (también en Releases).

Windows SmartScreen puede avisar que la app no está firmada: "Más información" → "Ejecutar de todas formas".

## Estado

| Fase | Contenido | Estado |
|------|-----------|--------|
| 0 | Herramienta de diagnóstico (consola) | ✅ |
| 1 | Proveedores: Razer, Apple (AirPods/Beats), mandos, Bluetooth genérico | ✅ |
| 2 | Interfaz de bandeja, autoarranque, notificaciones | ✅ |
| 3 | Investigación: Keychron K8 HE por 2.4 GHz ✅ (firmware propio); BlackShark V2 Pro Xbox ✅; Flydigi pendiente (no llegó) | en curso |

## Estructura

```
BatteryTray.sln
Directory.Build.props          configuración común (TFM, nullable, etc.)
src/BatteryTray.App/           fase 2: app de bandeja (WinForms)
src/BatteryTray.Core/          modelo, proveedores, monitor, configuración y log
  Providers/Razer/             protocolo de feature reports de Razer (OpenRazer) y headsets BlackShark
  Providers/Apple/             AirPods/Beats por BLE "proximity pairing"
  Providers/                   mandos (Windows.Gaming.Input) y Bluetooth genérico
tools/BatteryTray.Diag/        fase 0: diagnóstico por consola
tools/BatteryTray.Cli/         fase 1: consola para probar los proveedores
firmware/k8he-sunset/          fase 3c: firmware propio del K8 HE (parche, binario y cómo flashearlo)
tests/BatteryTray.Core.Tests/  tests de los decodificadores (xUnit)
```

## Requisitos

- Windows 10 2004 (19041) o superior; probado en Windows 11.
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) para compilar.

## Fase 0 — Diagnóstico

Herramienta de **solo lectura**: enumera dispositivos y propiedades, no envía ningún
comando ni report a los periféricos.

```
dotnet build -c Release
tools\BatteryTray.Diag\bin\Release\net8.0-windows10.0.19041.0\BatteryTray.Diag.exe
```

Opciones:

| Opción | Descripción |
|--------|-------------|
| `--ble <segundos>` | Duración del escaneo BLE (default 15; `0` lo desactiva) |
| `--no-gatt` | No leer el servicio GATT de batería de los dispositivos BLE |
| `--out <archivo>` | Ruta del reporte (default `diag-AAAAMMDD-HHMMSS.txt` en la carpeta actual) |

Secciones del reporte:

1. **HID** (HidSharp): VID/PID, interfaz USB (`MI`), colección (`COL`), usage page/usage,
   largos máximos y IDs de los input/output/feature reports.
2. **USB**: todos los dispositivos USB presentes, aunque no sean HID (receptores XInput,
   audio USB, adaptadores), con su clase y driver.
3. **Bluetooth emparejado**: clásico y LE, estado de conexión, devnodes asociados,
   la propiedad de batería que publica Windows y el servicio GATT Battery (0x180F).
4. **Mandos** (Windows.Gaming.Input): VID/PID y `BatteryReport`.
5. **Escaneo BLE**: advertisements de Apple "proximity pairing" (tipo `0x07`) en crudo,
   para identificar los AirPods.

El reporte incluye direcciones Bluetooth de tus dispositivos; tenelo en cuenta si lo compartís.

## Fase 1 — Proveedores

Cada proveedor cubre una **familia** de dispositivos y devuelve todos los que encuentra,
así la app detecta periféricos nuevos sin tocar código:

| Proveedor | Qué detecta | Cómo |
|-----------|-------------|------|
| Razer (HID) | Cualquier periférico Razer con batería | Feature reports de 90 bytes (protocolo de OpenRazer). Tabla con ~80 PIDs de OpenRazer; los modelos desconocidos se prueban con los transaction IDs conocidos. |
| Razer headset (HID) | BlackShark V2 Pro (2023 y Xbox) por su receptor 2.4 GHz | Reports de 64 B (ID 2) en la interfaz `FF00`: consultas `0x21` (batería) y `0x2A` (carga), protocolo de [blackshark-control](https://github.com/AbdullahSAhmad/blackshark-control) / OpenRazer PR #2862. |
| Apple (BLE) | AirPods y Beats | Escucha 8 s por consulta, en modo pasivo, los advertisements "proximity pairing" (company ID `0x004C`, tipo `0x07`); no deja el escaneo prendido para no ocupar la banda de 2.4 GHz de los receptores. Resolución de 10 %. Solo muestra los modelos emparejados con la PC. |
| Mandos | Cualquier mando reconocido por Windows | `Windows.Gaming.Input` → `TryGetBatteryReport()`. Los de Xbox informan en pasos gruesos. Es una lectura de respaldo: si otro proveedor ve el mismo VID:PID (p. ej. el Vader en modo XInput, que acá informa un 100 % fijo), se muestra solo la del otro. |
| Keychron (HID) | Teclados Keychron con el firmware propio (K8 HE "sunset") | Comando raw HID `0xCA` al teclado (cable) o a través del Keychron Link (2.4 GHz). Ver `firmware/k8he-sunset`. |
| Flydigi (HID) | Vader 5 Pro, Apex 5/6 (cable, receptor o Dock 2 Pro) | Comando `GET_INFO` del protocolo de SDL (byte 11: estado + nivel 0-5). El Vader solo informa pasos de 20 %, así que el número no cambia hasta bajar un escalón. Probado con el Vader 5 Pro y el Dock 2 Pro. |
| HID genérico | Cualquier dispositivo con el campo HID estándar de batería | Battery Strength (0x06:0x20) o State Of Charge (0x85), leído sin mandar comandos. |
| Bluetooth (Windows) | Teclados, mouse, auriculares Bluetooth | Propiedad de batería de la pila BT de Windows + servicio GATT Battery (`0x180F`). |

Si un proveedor falla, los demás siguen y sus dispositivos conservan la última lectura.

Los dispositivos se identifican por modelo (VID:PID o nombre), no por el puerto USB: cambiar un
receptor de puerto no los duplica ni rompe los alias o la lista de ocultos. La última lectura de cada
uno se guarda en `%AppData%\BatteryTray\devices.json`, así después de reiniciar siguen en la lista
("Desconectado · última lectura …") hasta que vuelven a responder; los que no responden en 30 días se olvidan.

**Mouse Razer "Windows bloquea el acceso"**: la batería se lee por la colección HID del mouse. Si la
clase de dispositivos Mouse de Windows tiene una seguridad restringida a administradores
(`D:P(A;;GA;;;SY)(A;;GA;;;BA)`, la pone algún otro programa), ningún programa sin permisos de
administrador puede abrirla y la app muestra el mouse con ese aviso en vez de la batería.
La app lo detecta sola: avisa con una notificación y, con un clic en el aviso o en el mouse dentro
de la ventana ("Reparar permisos del mouse"), se relanza como administrador (aviso de UAC), borra esa
restricción (vuelve al comportamiento de fábrica de Windows) y reinicia el receptor USB del mouse
(reiniciar solo la colección HID no alcanza; si igual sigue bloqueado, desenchufar y enchufar el receptor).
Lo mismo a mano: `tools\Reparar-PermisosMouse.ps1` como administrador (guarda un respaldo; `-SoloVer`
muestra el estado sin cambiar nada y `-Restaurar` la vuelve a poner). Si después de reiniciar la PC la
restricción vuelve, la está poniendo algún programa instalado (anticheat, software de periféricos).

### Probar

```
dotnet build -c Release
tools\BatteryTray.Cli\bin\Release\net8.0-windows10.0.19041.0\BatteryTray.Cli.exe [--watch] [--wait 10] [-v]
dotnet test
```

### Configuración

`%AppData%\BatteryTray\config.json` (se crea la primera vez). Los logs van a `%AppData%\BatteryTray\logs`.

| Clave | Default | Descripción |
|-------|---------|-------------|
| `pollIntervalSeconds` | 120 | Intervalo de consulta |
| `lowBatteryThreshold` | 20 | Umbral de aviso de batería baja (%) |
| `notifications` | true | Notificación de Windows con batería baja |
| `trayDevice` | null | Id del dispositivo que muestra el ícono (null = el más bajo) |
| `verboseLog` | false | Log detallado |
| `aliases` | `{}` | Nombre propio por id, p. ej. `{ "apple:201B": "Mis AirPods" }` |
| `hiddenDevices` | `[]` | Ids a ocultar |
| `providers.<x>.enabled` | true | Activa/desactiva cada proveedor |
| `providers.razer.probeUnknownDevices` | true | Probar modelos Razer que no están en la tabla |
| `providers.razer.extraDevices` | `[]` | `{ "pid": "0x00XX", "transactionId": "0x1F", "hasCharging": true, "waitMs": 60 }` |
| `providers.razerHeadset.enabled` | true | Headsets BlackShark V2 Pro por receptor |
| `providers.apple.onlyPairedModels` | true | Solo modelos emparejados (evita mostrar los AirPods de otros) |
| `providers.apple.minRssi` | -90 | Ignorar señales más débiles (dBm) |
| `providers.keychron.enabled` | true | Teclados Keychron con firmware propio |
| `providers.flydigi.enabled` | true | Mandos Flydigi |
| `providers.genericHid.enabled` | true | Proveedor HID genérico |

Los ids de cada dispositivo se ven en la salida de `BatteryTray.Cli`.

### Créditos

Los datos de protocolo (bytes, offsets y tablas de modelos) se tomaron de
[OpenRazer](https://github.com/openrazer/openrazer) y [CAPod](https://github.com/d4rken-org/capod).
No se copió código.
## Fase 2 — App de bandeja

```
dotnet build -c Release
src\BatteryTray.App\bin\Release\net8.0-windows10.0.19041.0\BatteryTray.exe
```

- **Ícono**: muestra el nivel más bajo (o el dispositivo que elijas) con un color según el nivel:
  verde > 50 %, amarillo ≤ 50 %, rojo ≤ umbral, azul cargando, gris sin datos. El tooltip lista todos.
- **Clic izquierdo**: ventana con todos los dispositivos (nivel, barra, carga, conexión, antigüedad de la
  lectura y partes de los AirPods). Clic en un dispositivo: fijarlo en el ícono, ocultarlo o copiar su id.
- **Clic derecho**: actualizar, elegir qué muestra el ícono, avisos de batería baja, inicio con Windows,
  dispositivos ocultos, abrir configuración y logs.
- **Notificaciones**: una por dispositivo al cruzar el umbral; se vuelve a avisar cuando sube 5 % por encima o se carga.
- **Inicio con Windows**: clave `Run` del usuario (sin administrador). Se registra la ruta actual del `.exe`,
  así que conviene correrlo desde una carpeta fija (por ejemplo, publicándolo con
  `dotnet publish src\BatteryTray.App -c Release -o %LocalAppData%\Programs\BatteryTray`).
- **Configuración**: si editás `config.json` mientras la app corre, se recarga sola.
- Sigue el tema claro/oscuro de Windows y la escala de pantalla.
- `BatteryTray.exe --preview salida.png` guarda una imagen de la ventana con los dispositivos reales.
## Dispositivos identificados

| Dispositivo | Conexión | VID:PID | Notas |
|-------------|----------|---------|-------|
| Razer Viper V3 Pro SE | receptor HyperPolling 2.4 GHz | `1532:00DF` | MI_00 con feature report de 91 B (protocolo Razer) |
| Keychron K8 HE | cable | `3434:0E80` | MI_01: raw HID QMK (`FF60:0061`, 32 B) |
| Keychron K8 HE por 2.4 GHz → Keychron Link | USB | `3434:D030` | MI_03: raw HID (`FF60:0061`); MI_01: page `0x8C` con feature reports de 1000 B |
| AirPods 4 ANC | Bluetooth clásico | BT `004C:201B` | Windows no expone batería; BLE proximity pairing con modelo `0x201B` (bytes `1B 20`) |
| Mando Xbox | Xbox Wireless Adapter `045E:02FE` | `045E:0B12` | `Windows.Gaming.Input` devuelve `BatteryReport` (70 %, descargando) |
| BlackShark V2 Pro Xbox | receptor 2.4 GHz | `1532:0A49` | MI_03 COL01: `FF00:0001`, in/out report #2 de 64 B (sin feature reports) |
| Flydigi Vader 5 Pro | Dock 2 Pro `37D7:6001` (2.4 GHz) | `37D7:2401` | MI_01: `FFA0:0001`, reports sin número de 33 B (`5A A5 01 02` → GET_INFO); MI_00 XInput (WGI informa 100 % fijo). El `2401` solo existe con el mando prendido |

## Licencia

[GPL-2.0-or-later](LICENSE). El firmware de `firmware/k8he-sunset` deriva del firmware de Keychron
(QMK) y del módulo SignalRGB de SRGBmods, ambos GPL-2.0-or-later.
