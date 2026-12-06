# Firmware K8 HE "sunset" (v4)

Firmware propio para el **Keychron K8 HE ANSI** (`3434:0E80`), basado en el firmware oficial de
Keychron 1.1.1 (`Keychron/qmk_firmware`, rama `2025q3`, ver `BASE.txt`).

| Qué trae | Detalle |
|----------|---------|
| Keymap | El configurado en Keychron Launcher (export del 2026-10-08): el de Keychron, con F20/F21/F22 arriba a la derecha en la capa Windows. Verificado tecla por tecla contra el `.bin` compilado. |
| Sunset Wave | Efecto RGB propio; `Fn + Backspace` lo activa. |
| SignalRGB | Protocolo 1.0.6, por cable y por 2.4 GHz. Por cable lo toma el plugin "Keychron K8 HE QMK Keyboard". Por 2.4 GHz SignalRGB ve el receptor Keychron Link (`3434:D030`, interfaz 3) y no el teclado: lo toma el plugin propio `signalrgb/Keychron_K8_HE_Link_24GHz.js` (ver abajo). |
| Batería | Comando raw HID `0xCA` (ver `battery_hid.h` en el parche). Lo usa BatteryTray. |
| 2.4 GHz | `WILRESS_RAW_ENABLE`: el teclado atiende comandos raw HID que llegan por el Keychron Link. Cada paquete recibido tiene su propio buffer (antes compartían uno y las ráfagas se pisaban). |
| Perfil HE | Valores de fábrica = perfil "Default" exportado del Launcher (solo se usan si el perfil se resetea). |

## Versiones

| Archivo | Cambios |
|---------|---------|
| `K8HE_ANSI_sunset_signalrgb_battery_v4.bin` | SignalRGB también por 2.4 GHz y arreglo del buffer raw HID inalámbrico. Fecha de compilación fijada en 2026-10-08 (la misma que el v3), así VIA no resetea el keymap guardado. |
| `K8HE_ANSI_sunset_signalrgb_battery_v3.bin` | SignalRGB solo por cable, batería `0xCA`. |

## Compilar

Requiere [QMK MSYS](https://msys.qmk.fm/). En la consola de QMK MSYS:

```
git clone --depth 1 --branch 2025q3 https://github.com/Keychron/qmk_firmware.git
cd qmk_firmware
git submodule update --init --depth 1 lib/chibios lib/chibios-contrib lib/printf
git am <ruta-a-BatteryTray>/firmware/k8he-sunset/0001-k8he-sunset-signalrgb-bateria.patch
git apply <ruta-a-BatteryTray>/firmware/k8he-sunset/0002-k8he-sunset-signalrgb-24ghz.patch
make keychron/k8_he/ansi:sunset
```

VIA guarda en la EEPROM una marca derivada del **día** de compilación (año, mes y día de
`QMK_BUILDDATE`, no la hora). Si el día cambia, al arrancar el keymap guardado vuelve al de
fábrica de este firmware. El v4 se compiló con la fecha fijada en `2026-10-08` (modificando
temporalmente `lib/python/qmk/cli/generate/version_h.py` para leerla de una variable de entorno)
para que actualizar desde el v3 no toque nada. Un build nuevo sin ese truco resetea el keymap.

## Flashear

1. Teclado **por cable**, en modo cable.
2. Entrar al bootloader: desenchufar, mantener apretado el botón de reset (debajo de la barra
   espaciadora) o `Esc`, y enchufar. Aparece `STM32 BOOTLOADER` (`0483:DF11`).
3. QMK Toolbox → abrir el `.bin` → **Flash**. Sin QMK Toolbox, desde la consola de QMK MSYS:
   ```
   dfu-util -a 0 -d 0483:DF11 -s 0x08000000:leave -D "/c/Users/Wilson/Downloads/SonarChatMix/BatteryTray/firmware/k8he-sunset/K8HE_ANSI_sunset_signalrgb_battery_v4.bin"
   ```
   Un `Error during download get_status` al final es normal (el teclado ya salió del bootloader).

Desde el v3 no se pierde nada: keymap, calibración, perfiles HE, curva y RGB quedan como estaban.
Si venís de otro firmware, el keymap de VIA vuelve al de fábrica de este firmware (que es el tuyo).

Para volver atrás: flashear `K8HE_ANSI_sunset_signalrgb_battery_v3.bin` de la misma forma.

## Plugin de SignalRGB para el Link

`signalrgb/Keychron_K8_HE_Link_24GHz.js` (GPL-2.0, derivado del plugin QMK oficial del K8 HE).
No existe uno oficial: la documentación de SignalRGB dice que QMK solo está soportado por cable.

Instalación: copiarlo a `Documents\WhirlwindFX\Plugins` y reiniciar SignalRGB. Aparece como
"Keychron K8 HE QMK (2.4 GHz Link)".

- Se engancha solo a la interfaz raw HID del Link (`FF60:0061`).
- Al iniciar identifica el teclado del otro lado (VID/PID que Keychron agrega a la respuesta del
  comando VIA `0x01`) y avisa si el firmware no atiende SignalRGB por 2.4 GHz (v3 u oficial).
- Manda solo los grupos de 9 LEDs que cambiaron, con un refresco completo por segundo, y
  reactiva el modo SignalRGB cada 2 segundos (si el teclado se apaga y prende, el Link sigue
  conectado y SignalRGB no reinicia el plugin).
- Ajustes: **Frame Rate (2.4 GHz)** (15–60, por defecto 30) y **Packet Delay** (0–4 ms).

Si el teclado está en 2.4 GHz y además enchufado por cable para cargar, SignalRGB lo ve dos
veces (el plugin por cable y este). Deshabilitar uno de los dos para que no se peleen.

## SignalRGB por 2.4 GHz: qué esperar

- El teclado no manda nada por cuadro (solo responde a errores), así que el tráfico es de ida:
  hasta 10 paquetes de 32 bytes por cuadro con efectos animados, casi nada con efectos quietos.
  No está medido cuántos cuadros por segundo banca el Link sin sumar latencia a las teclas.
- El Link intercepta algunos comandos (`0xB0`–`0xBF`); no está probado que deje pasar los de
  SignalRGB (`0x21`–`0x28`). Si no, el plugin lo avisa al iniciar.
- Cada paquete que llega por radio reinicia el temporizador de bajo consumo: con SignalRGB
  mandando, el teclado no entra en reposo y gasta más batería.
- El apagado de la luz por inactividad (por defecto 10 minutos sin teclas, configurable en el
  Launcher) sigue funcionando: SignalRGB no lo reinicia.
