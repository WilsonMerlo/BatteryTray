// Keychron K8 HE ANSI por 2.4 GHz, a través del receptor Keychron Link (3434:D030).
//
// Requiere el firmware "sunset" v4 o posterior (atiende el protocolo SignalRGB 1.0.6 también por
// el Link). Con el firmware oficial o con el v3 el teclado no responde a estos comandos.
//
// Derivado de Keychron_K8_HE_QMK_ANSI_Keyboard.js (SRGBmods/qmk-plugins, GPL-2.0-or-later):
// mismo layout y mismo protocolo. Cambios para el enlace inalámbrico:
//  - Se engancha a la interfaz raw HID del Link (uso FF60:0061), no a la del teclado.
//  - Los pedidos con respuesta se reintentan y esperan más: por radio el primer paquete después
//    de un rato quieto se pierde (despierta el enlace) y las respuestas tardan cientos de ms.
//  - Solo se mandan los grupos de LEDs que cambiaron, con un refresco completo periódico.
//  - El modo SignalRGB se reactiva periódicamente: si el teclado se apaga y prende, el Link sigue
//    conectado y SignalRGB no vuelve a inicializar el plugin.
//
// Este archivo es GPL-2.0-or-later, como el original.

export function Name() { return "Keychron K8 HE QMK (2.4 GHz Link)"; }
export function Version() { return "1.0.0"; }
export function VendorId() { return 0x3434; }
export function ProductId() { return 0xD030; }
export function Publisher() { return "K8 HE sunset"; }
export function Documentation() { return "qmk/srgbmods-qmk-firmware"; }
export function DeviceType() { return "keyboard"; }
export function Size() { return [17, 6]; }
export function DefaultPosition() { return [10, 100]; }
export function DefaultScale() { return 8.0; }
/* global
shutdownMode:readonly
shutdownColor:readonly
LightingMode:readonly
forcedColor:readonly
frameRate:readonly
packetDelay:readonly
*/
export function ControllableParameters() {
	return [
		{"property":"shutdownMode", "group":"lighting", "label":"Shutdown Mode", "type":"combobox", "values":["SignalRGB", "Hardware"], "default":"SignalRGB"},
		{"property":"shutdownColor", "group":"lighting", "label":"Shutdown Color", "min":"0", "max":"360", "type":"color", "default":"000000"},
		{"property":"LightingMode", "group":"lighting", "label":"Lighting Mode", "type":"combobox", "values":["Canvas", "Forced"], "default":"Canvas"},
		{"property":"forcedColor", "group":"lighting", "label":"Forced Color", "min":"0", "max":"360", "type":"color", "default":"009bde"},
		{"property":"frameRate", "group":"settings", "label":"Frame Rate (2.4 GHz)", "description":"Cuadros por segundo que se mandan por el Link. Bajalo si las teclas se sienten lentas o el efecto se traba.", "type":"combobox", "values":["15", "20", "30", "45", "60"], "default":"30"},
		{"property":"packetDelay", "group":"settings", "label":"Packet Delay (ms)", "description":"Pausa entre paquetes de un mismo cuadro. Subilo si algunos grupos de teclas quedan con colores viejos.", "type":"combobox", "values":["0", "1", "2", "4"], "default":"0"},
	];
}

// Protocolo SignalRGB 1.0.6 (ver signalrgb.h del firmware).
const CmdQmkVersion = 0x21;
const CmdProtocolVersion = 0x22;
const CmdStreamRgb = 0x24;
const CmdModeEnable = 0x25;
const CmdModeDisable = 0x26;
const CmdTotalLeds = 0x27;
const CmdFirmwareType = 0x28;
const CmdViaProtocolVersion = 0x01;   // de VIA; por 2.4 GHz Keychron agrega el VID/PID del teclado

const PluginProtocolVersion = "1.0.6";
const MainlineQMKFirmware = 1;
const VIAFirmware = 2;
const K8HeAnsiPid = 0x0E80;

const ReportLength = 33;              // Report ID 0 + 32 bytes
const LedsPerPacket = 9;              // el firmware rechaza 10 o más por paquete
const RequestAttempts = 3;
const ReadSliceMs = 50;
const MaxEmptyReads = 12;             // 12 x 50 ms = ~600 ms de espera por intento
const MaxReadsPerAttempt = 64;        // tope por si llegan muchos reports ajenos (Launcher, BatteryTray)
const DefaultFrameRate = 30;

const vKeys =
	[
		0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
		16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32,
		33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49,
		50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62,
		63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75,
		76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86
	];
const vKeyNames =
	[
		"Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "Print Screen", "F23", "F24",
		"`", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "+", "Backspace", "Insert", "Home", "Page Up",
		"Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\", "Del", "End", "Page Down",
		"CapsLock", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter",
		"Left Shift", "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "Right Shift", "Up Arrow",
		"Left Ctrl", "Left Win", "Left Alt", "Space", "Right Alt", "Right Win", "Fn", "Right Ctrl", "Left Arrow", "Down Arrow", "Right Arrow",
	];
const vKeyPositions =
	[
		[0, 0],         [2, 0], [3, 0], [4, 0], [5, 0], [6, 0], [7, 0], [8, 0], [9, 0], [10, 0], [11, 0], [12, 0], [13, 0], [14, 0], [15, 0], [16, 0],
		[0, 1], [1, 1], [2, 1], [3, 1], [4, 1], [5, 1], [6, 1], [7, 1], [8, 1], [9, 1], [10, 1], [11, 1], [12, 1], [13, 1], [14, 1], [15, 1], [16, 1],
		[0, 2], [1, 2], [2, 2], [3, 2], [4, 2], [5, 2], [6, 2], [7, 2], [8, 2], [9, 2], [10, 2], [11, 2], [12, 2], [13, 2], [14, 2], [15, 2], [16, 2],
		[0, 3], [1, 3], [2, 3], [3, 3], [4, 3], [5, 3], [6, 3], [7, 3], [8, 3], [9, 3], [10, 3], [11, 3],          [13, 3],
		[0, 4],         [2, 4], [3, 4], [4, 4], [5, 4], [6, 4], [7, 4], [8, 4], [9, 4], [10, 4], [11, 4],          [13, 4],          [15, 4],
		[0, 5], [1, 5], [2, 5],                         [6, 5],                         [10, 5], [11, 5], [12, 5], [13, 5], [14, 5], [15, 5], [16, 5],
	];

const LedCount = vKeys.length;

let initialized = false;
let lastSent = [];                    // último color mandado por LED (r, g, b); -1 = desconocido
let framesSinceFullRefresh = 0;
let framesSinceModeAssert = 0;

export function LedNames() { return vKeyNames; }
export function LedPositions() { return vKeyPositions; }

export function Initialize() {
	initialized = false;
	resetSentCache();
	applyFrameRate();

	const identity = request(CmdViaProtocolVersion);

	if(identity) {
		const vid = (identity[3] << 8) | identity[4];
		const pid = (identity[5] << 8) | identity[6];
		log("Teclado del otro lado del Link: VID 0x" + hex4(vid) + ", PID 0x" + hex4(pid));

		if(vid !== 0 && pid !== K8HeAnsiPid) {
			device.notify("Teclado inesperado", "El Link tiene conectado un teclado con PID 0x" + hex4(pid) + ". Este plugin es para el K8 HE ANSI (0x0E80).", 2);
		}
	} else {
		log("Sin respuesta del teclado por el Link: ¿apagado, dormido o en modo cable? Se sigue intentando mientras SignalRGB esté abierto.");
	}

	const firmwareType = request(CmdFirmwareType);

	if(firmwareType) {
		if(firmwareType[1] === VIAFirmware) {
			log("Firmware: VIA");
		} else if(firmwareType[1] === MainlineQMKFirmware) {
			log("Firmware: mainline");
		} else {
			device.notify("Unsupported Firmware", "Click the Documentation button to learn more.", 3, "Documentation");
		}

		const qmk = request(CmdQmkVersion);

		if(qmk) {
			log("QMK: " + qmk[1] + "." + qmk[2] + "." + qmk[3]);
		}

		const protocol = request(CmdProtocolVersion);

		if(protocol) {
			const version = protocol[1] + "." + protocol[2] + "." + protocol[3];
			log("Protocolo SignalRGB: " + version);

			if(version !== PluginProtocolVersion) {
				device.notify("Unsupported Protocol Version", "Este plugin es para el protocolo " + PluginProtocolVersion + "; el teclado tiene " + version + ".", 2, "Documentation");
			}
		}

		const leds = request(CmdTotalLeds);

		if(leds) {
			log("LEDs del teclado: " + leds[1]);

			if(leds[1] !== LedCount) {
				log("Atención: el plugin maneja " + LedCount + " LEDs y el teclado informa " + leds[1] + ".");
			}
		}
	} else if(identity) {
		// El teclado contesta por el Link (comando de VIA) pero no a SignalRGB.
		device.notify("SignalRGB sin respuesta por 2.4 GHz", "El teclado responde por el Link pero no a los comandos de SignalRGB. Revisá que tenga el firmware sunset v4: el v3 y el oficial solo los atienden por cable.", 3);
		log("Sin respuesta a SignalRGB por el Link: firmware anterior al v4, o el Link no deja pasar los comandos 0x21-0x28.");
	}

	writeReport([CmdModeEnable]);
	framesSinceModeAssert = 0;
	framesSinceFullRefresh = 0;
	initialized = true;
}

export function Render() {
	if(!initialized) {
		return;
	}

	const fps = currentFrameRate();

	// Reactivar el modo SignalRGB cada ~2 s (no tiene respuesta y no borra los LEDs).
	if(++framesSinceModeAssert >= fps * 2) {
		writeReport([CmdModeEnable]);
		framesSinceModeAssert = 0;
	}

	// Refresco completo cada ~1 s: repone paquetes perdidos por radio y los LEDs que
	// pisaron los indicadores del teclado (Bloq Mayús, batería, conexión).
	const full = ++framesSinceFullRefresh >= fps;

	if(full) {
		framesSinceFullRefresh = 0;
	}

	sendColors(null, full);
}

export function Shutdown(SystemSuspending) {
	initialized = false;

	// Dos veces: por radio un paquete suelto se puede perder.
	for(let i = 0; i < 2; i++) {
		if(SystemSuspending) {
			sendColors("#000000", true);
		} else if(shutdownMode === "SignalRGB") {
			sendColors(shutdownColor, true);
		} else {
			writeReport([CmdModeDisable]);
		}

		device.pause(20);
	}

	setFrameRate(DefaultFrameRate);
}

export function onframeRateChanged() {
	applyFrameRate();
}

export function Validate(endpoint) {
	return endpoint.usage_page === 0xFF60 && endpoint.usage === 0x0061;
}

function sendColors(overrideColor, forceFull) {
	const rgb = grabColors(overrideColor);
	const delay = parseInt(packetDelay, 10) || 0;

	for(let start = 0; start < LedCount; start += LedsPerPacket) {
		const count = Math.min(LedsPerPacket, LedCount - start);
		const chunk = rgb.slice(start * 3, (start + count) * 3);

		if(!forceFull && sameAsSent(start, chunk)) {
			continue;
		}

		if(writeReport([CmdStreamRgb, start, count].concat(chunk))) {
			for(let i = 0; i < chunk.length; i++) {
				lastSent[(start * 3) + i] = chunk[i];
			}
		}

		if(delay > 0) {
			device.pause(delay);
		}
	}
}

function sameAsSent(start, chunk) {
	for(let i = 0; i < chunk.length; i++) {
		if(lastSent[(start * 3) + i] !== chunk[i]) {
			return false;
		}
	}

	return true;
}

function resetSentCache() {
	lastSent = new Array(LedCount * 3).fill(-1);
}

function grabColors(overrideColor) {
	if(overrideColor) {
		return solidColor(hexToRgb(overrideColor));
	}

	if(LightingMode === "Forced") {
		return solidColor(hexToRgb(forcedColor));
	}

	const rgb = new Array(LedCount * 3).fill(0);

	for(let i = 0; i < LedCount; i++) {
		const color = device.color(vKeyPositions[i][0], vKeyPositions[i][1]);
		const index = vKeys[i] * 3;
		rgb[index] = color[0];
		rgb[index + 1] = color[1];
		rgb[index + 2] = color[2];
	}

	return rgb;
}

function solidColor(color) {
	const rgb = new Array(LedCount * 3).fill(0);

	for(let i = 0; i < LedCount; i++) {
		const index = vKeys[i] * 3;
		rgb[index] = color[0];
		rgb[index + 1] = color[1];
		rgb[index + 2] = color[2];
	}

	return rgb;
}

// Manda un comando y devuelve la respuesta sin el Report ID (respuesta[0] = comando), o null.
function request(command) {
	for(let attempt = 0; attempt < RequestAttempts; attempt++) {
		clearReadBuffer();

		if(!writeReport([command])) {
			continue;
		}

		const reply = waitForReply(command);

		if(reply) {
			return reply;
		}
	}

	return null;
}

function waitForReply(command) {
	let emptyReads = 0;

	for(let reads = 0; reads < MaxReadsPerAttempt && emptyReads < MaxEmptyReads; reads++) {
		let packet;

		try {
			packet = device.read([0x00], ReportLength, ReadSliceMs);
		} catch(error) {
			emptyReads++;
			continue;
		}

		if(device.getLastReadSize() <= 0 || !packet || packet.length < 2) {
			emptyReads++;
			continue;
		}

		const offset = packet[0] === 0x00 ? 1 : 0;

		if(packet[offset] === command) {
			return packet.slice(offset);
		}
	}

	return null;
}

function writeReport(data) {
	try {
		const result = device.write([0x00].concat(data), ReportLength);

		return result !== -1 && result !== false;
	} catch(error) {
		return false;
	}
}

function clearReadBuffer() {
	if(typeof device.clearReadBuffer === "function") {
		device.clearReadBuffer();
	}
}

function currentFrameRate() {
	return parseInt(frameRate, 10) || DefaultFrameRate;
}

function applyFrameRate() {
	setFrameRate(currentFrameRate());
	framesSinceFullRefresh = 0;
	framesSinceModeAssert = 0;
}

function setFrameRate(fps) {
	if(typeof device.setFrameRateTarget === "function") {
		device.setFrameRateTarget(fps);
	}
}

function hexToRgb(hex) {
	const result = /^#?([a-f\d]{2})([a-f\d]{2})([a-f\d]{2})$/i.exec(hex);

	if(!result) {
		return [0, 0, 0];
	}

	return [parseInt(result[1], 16), parseInt(result[2], 16), parseInt(result[3], 16)];
}

function hex4(value) {
	return ("0000" + value.toString(16).toUpperCase()).slice(-4);
}

function log(message) {
	device.log("K8 HE Link: " + message);
}
