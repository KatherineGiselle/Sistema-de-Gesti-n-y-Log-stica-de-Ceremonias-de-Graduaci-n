(function () {
  "use strict";
  const $ = (id) => document.getElementById(id);
  const CLAVE = "escaner.sesion";
  const MS_RESULTADO_OK = 2200, MS_RESULTADO_ERROR = 4000, MS_MISMO_CODIGO = 5000;

  let sesion = null;
  let flujo = null, detector = null, escaneando = false, ocupado = false;
  const recientes = new Map();
  let aceptados = 0, temporizadorResultado = null, wakeLock = null;

  const leerSesion = () => { try { return sessionStorage.getItem(CLAVE); } catch (_) { return null; } };
  const guardarSesion = (s) => { try { s ? sessionStorage.setItem(CLAVE, s) : sessionStorage.removeItem(CLAVE); } catch (_) {} };

  async function api(metodo, ruta, cuerpo) {
    const r = await fetch(ruta, {
      method: metodo, cache: "no-store", credentials: "omit",
      headers: Object.assign({ "Content-Type": "application/json" }, sesion ? { "X-Sesion": sesion } : {}),
      body: cuerpo ? JSON.stringify(cuerpo) : undefined,
    });
    let datos = null;
    try { datos = await r.json(); } catch (_) {}
    if (!r.ok) { const e = new Error((datos && datos.mensaje) || `Error ${r.status}`); e.estado = r.status; throw e; }
    return datos;
  }

  function mostrarVincular(mensaje, esError) {
    detenerCamara();
    $("pEscanear").classList.add("oculto");
    $("pVincular").classList.remove("oculto");
    if (mensaje) { const p = $("vincularTexto"); p.textContent = mensaje; p.classList.toggle("error-txt", !!esError); }
  }

  function mostrarEscaner(info) {
    $("estacionNombre").textContent = info.estacion || "Estación";
    $("eventoNombre").textContent = info.evento || "";
    $("pVincular").classList.add("oculto");
    $("pEscanear").classList.remove("oculto");
  }

  async function iniciar() {
    const m = location.pathname.match(/^\/v\/([A-Za-z0-9]+)$/);
    if (m) {
      history.replaceState(null, "", "/");
      try {
        const r = await api("POST", "/api/vincular", { codigo: m[1].toUpperCase(), dispositivo: "" });
        sesion = r.sesion; guardarSesion(sesion);
        mostrarEscaner(r);
        return;
      } catch (e) { return mostrarVincular(e.message, true); }
    }
    sesion = leerSesion();
    if (!sesion) return mostrarVincular();
    try { mostrarEscaner(await api("GET", "/api/estado")); }
    catch (e) { sesion = null; guardarSesion(null); mostrarVincular(e.message, true); }
  }

  setInterval(async () => {
    if (!sesion) return;
    try { await api("GET", "/api/estado"); }
    catch (e) { if (e.estado === 401) { sesion = null; guardarSesion(null); mostrarVincular(e.message, true); } }
  }, 20000);

  const camaraDisponible = () => !!(window.isSecureContext && navigator.mediaDevices && navigator.mediaDevices.getUserMedia);

  async function iniciarCamara() {
    if (!camaraDisponible()) {
      aviso("La cámara en vivo no está disponible en esta conexión. Usa “Tomar foto del QR”.");
      return;
    }
    try {
      flujo = await navigator.mediaDevices.getUserMedia({
        audio: false,
        video: { facingMode: { ideal: "environment" }, width: { ideal: 1280 }, height: { ideal: 720 } },
      });
    } catch (e) {
      aviso(e && e.name === "NotAllowedError"
        ? "No se dio permiso para la cámara. Actívalo en el navegador o usa “Tomar foto del QR”."
        : "No se pudo abrir la cámara. Usa “Tomar foto del QR”.");
      return;
    }
    const video = $("video");
    video.srcObject = flujo;
    await video.play().catch(() => {});
    if ("BarcodeDetector" in window) {
      try {
        const formatos = await window.BarcodeDetector.getSupportedFormats();
        if (formatos.includes("qr_code")) detector = new window.BarcodeDetector({ formats: ["qr_code"] });
      } catch (_) { detector = null; }
    }
    escaneando = true;
    $("btnCamara").textContent = "Detener cámara";
    aviso("Apunta al código QR");
    pedirPantallaEncendida();
    bucle();
  }

  function detenerCamara() {
    escaneando = false;
    if (flujo) { flujo.getTracks().forEach((t) => t.stop()); flujo = null; }
    $("video").srcObject = null;
    $("btnCamara").textContent = "Iniciar cámara";
    if (wakeLock) { wakeLock.release().catch(() => {}); wakeLock = null; }
  }

  async function pedirPantallaEncendida() {
    try { if ("wakeLock" in navigator) wakeLock = await navigator.wakeLock.request("screen"); } catch (_) {}
  }

  async function bucle() {
    if (!escaneando) return;
    if (!ocupado) {
      try {
        const codigo = await leerCuadro();
        if (codigo) await procesar(codigo);
      } catch (_) { /* cuadro ilegible: se intenta con el siguiente */ }
    }
    setTimeout(bucle, detector ? 90 : 140);
  }

  async function leerCuadro() {
    const video = $("video");
    if (!video.videoWidth) return null;
    const vw = video.videoWidth, vh = video.videoHeight;
    const zx = vw * 0.15, zy = vh * 0.15, zw = vw * 0.70, zh = vh * 0.70;
    if (detector) {
      const res = await detector.detect(video);
      const centrados = res.filter((r) => {
        const b = r.boundingBox, cx = b.x + b.width / 2, cy = b.y + b.height / 2;
        return cx >= zx && cx <= zx + zw && cy >= zy && cy <= zy + zh;
      });
      if (!centrados.length) return null;
      const d = (r) => Math.hypot(r.boundingBox.x + r.boundingBox.width / 2 - vw / 2, r.boundingBox.y + r.boundingBox.height / 2 - vh / 2);
      return centrados.sort((a, b) => d(a) - d(b))[0].rawValue;
    }
    const escala = Math.min(1, 720 / zw);
    const w = Math.round(zw * escala), h = Math.round(zh * escala);
    const lienzo = $("lienzo"); lienzo.width = w; lienzo.height = h;
    const ctx = lienzo.getContext("2d", { willReadFrequently: true });
    ctx.drawImage(video, zx, zy, zw, zh, 0, 0, w, h);
    const img = ctx.getImageData(0, 0, w, h);
    const r = window.jsQR(img.data, w, h, { inversionAttempts: "dontInvert" });
    return r ? r.data : null;
  }

  async function leerFoto(archivo) {
    const url = URL.createObjectURL(archivo);
    try {
      const img = await new Promise((ok, mal) => { const i = new Image(); i.onload = () => ok(i); i.onerror = mal; i.src = url; });
      const escala = Math.min(1, 1200 / Math.max(img.width, img.height));
      const w = Math.round(img.width * escala), h = Math.round(img.height * escala);
      const lienzo = $("lienzo"); lienzo.width = w; lienzo.height = h;
      const ctx = lienzo.getContext("2d", { willReadFrequently: true });
      ctx.drawImage(img, 0, 0, w, h);
      const r = window.jsQR(ctx.getImageData(0, 0, w, h).data, w, h, { inversionAttempts: "attemptBoth" });
      if (!r) return mostrarResultado({ ok: false, motivo: "ilegible", mensaje: "No se encontró un QR en la foto. Acércate y vuelve a intentar." });
      await procesar(r.data, true);
    } finally { URL.revokeObjectURL(url); }
  }

  async function procesar(codigo, forzar) {
    codigo = String(codigo || "").trim();
    if (!codigo) return;
    const ahora = Date.now();
    for (const [c, t] of recientes) if (ahora - t > MS_MISMO_CODIGO) recientes.delete(c);
    if (!forzar && recientes.has(codigo)) { recientes.set(codigo, ahora); return; }   // sigue frente a la cámara
    recientes.set(codigo, ahora);
    ocupado = true;
    try {
      const r = await api("POST", "/api/validar", { token: codigo });
      if (r.ok) { aceptados++; $("contAceptados").textContent = aceptados; }
      mostrarResultado(r);
    } catch (e) {
      if (e.estado === 401) { sesion = null; guardarSesion(null); return mostrarVincular(e.message, true); }
      mostrarResultado({ ok: false, motivo: "red", mensaje: e.message.includes("fetch") ? "Sin conexión con la computadora de control. Revisa el Wi-Fi." : e.message });
    }
  }

  function mostrarResultado(r) {
    const caja = $("resultado");
    const esAviso = ["antes_del_evento", "aun_no_abre"].includes(r.motivo);
    caja.className = "resultado " + (r.ok ? "ok" : esAviso ? "aviso" : "error");
    $("resIcono").textContent = r.ok ? "✓" : esAviso ? "!" : "✕";
    $("resTitulo").textContent = r.ok ? (r.tipoTxt || "Acceso permitido") : (r.mensaje || "No válido");
    $("resNombre").textContent = r.nombre ? (r.tipo === "alumno" ? r.nombre : `De: ${r.nombre}`) : "";
    const partes = [];
    if (r.ok) partes.push(r.mensaje);
    if (r.asiento && r.tipo === "alumno") partes.push(`Asiento ${r.asiento}`);
    if (r.asiento && r.tipo !== "alumno") partes.push(`Graduado en ${r.asiento}`);
    if (!r.ok && r.tipoTxt) partes.push(r.tipoTxt);
    $("resDetalle").textContent = partes.join(" · ");
    sonar(r.ok);
    if (navigator.vibrate) navigator.vibrate(r.ok ? 120 : [90, 60, 90, 60, 160]);

    clearTimeout(temporizadorResultado);
    temporizadorResultado = setTimeout(limpiarResultado, r.ok ? MS_RESULTADO_OK : MS_RESULTADO_ERROR);
  }

  function limpiarResultado() {
    $("resultado").className = "resultado oculto";
    ["resIcono", "resTitulo", "resNombre", "resDetalle"].forEach((id) => ($(id).textContent = ""));
    ocupado = false;
  }

  let audio = null;
  function sonar(ok) {
    try {
      audio = audio || new (window.AudioContext || window.webkitAudioContext)();
      const o = audio.createOscillator(), g = audio.createGain();
      o.type = "sine"; o.frequency.value = ok ? 880 : 220;
      g.gain.setValueAtTime(0.25, audio.currentTime);
      g.gain.exponentialRampToValueAtTime(0.001, audio.currentTime + (ok ? 0.18 : 0.45));
      o.connect(g); g.connect(audio.destination); o.start(); o.stop(audio.currentTime + (ok ? 0.2 : 0.5));
    } catch (_) {}
  }

  function aviso(texto) { $("visorAviso").textContent = texto; }

  $("btnCamara").addEventListener("click", () => (escaneando ? detenerCamara() : iniciarCamara()));
  $("inputFoto").addEventListener("change", async (e) => {
    const f = e.target.files[0]; e.target.value = "";
    if (f) { ocupado = false; await leerFoto(f); }
  });
  $("formManual").addEventListener("submit", async (e) => {
    e.preventDefault();
    const campo = $("inputManual"); const v = campo.value; campo.value = "";
    if (v.trim()) { ocupado = false; await procesar(v, true); }
  });
  $("resultado").addEventListener("click", () => { clearTimeout(temporizadorResultado); limpiarResultado(); });
  $("btnSalir").addEventListener("click", async () => {
    try { if (sesion) await api("POST", "/api/salir"); } catch (_) {}
    sesion = null; guardarSesion(null); aceptados = 0; $("contAceptados").textContent = "0";
    mostrarVincular("Listo: este celular ya no está conectado y no guardó ningún dato.");
  });
  document.addEventListener("visibilitychange", () => { if (document.hidden && escaneando) detenerCamara(); });

  if (!camaraDisponible()) aviso("Cámara en vivo no disponible: usa “Tomar foto del QR” o escribe el código.");
  iniciar();
})();