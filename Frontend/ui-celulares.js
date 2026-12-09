const Celulares = {
  estado: null,
  timer: null,

  async cargar() {
    this.estado = await ITT.api.getMovil();
    this.pintar();
  },

  entrar() {
    this.cargar().catch((e) => this.pintarError(e));
    clearInterval(this.timer);
    this.timer = setInterval(() => { if (this.estado && this.estado.activo) this.cargar().catch(() => {}); }, 3000);
  },

  salir() { clearInterval(this.timer); this.timer = null; },

  pintarError(e) {
    $("#celPanel").innerHTML = `<p class="empty-state">${esc(e.message || String(e))}</p>`;
  },

  pintar() {
    const s = this.estado, panel = $("#celPanel");
    if (!s) return;
    if (s.soloEscritorio) {
      panel.innerHTML = `<p class="empty-state">El escaneo con celulares solo funciona dentro de la aplicación de escritorio.</p>`;
      return;
    }
    if (!App.evento) {
      panel.innerHTML = `<p class="empty-state">No hay ceremonias. Crea una en el módulo Eventos.</p>`;
      return;
    }

    if (!s.activo) {
      panel.innerHTML = `
        <div class="panel-title-row">
          <div><h3 style="margin:0 0 4px;">Escanear con celulares</h3>
          <p class="subtitle">Cualquier celular conectado a la misma red Wi-Fi que esta computadora puede funcionar como escáner, sin instalar nada y sin guardar datos de los graduados.</p></div>
          <button class="btn-primary" data-cel="iniciar">Activar para “${esc(App.evento.nombre)}”</button>
        </div>
        ${this.ayuda()}`;
      return;
    }

    const otraCeremonia = s.eventoId !== App.eventoId;
    const tarjetas = s.estaciones.map((e) => `
      <div class="panel" style="text-align:center;padding:14px;">
        <div style="font-weight:700;margin-bottom:6px;">${esc(e.nombre)}</div>
        <div style="width:170px;height:170px;margin:0 auto;">${ITT.qr.svg(e.url, { quiet: 2 })}</div>
        <div class="hint" style="margin:6px 0;word-break:break-all;font-size:11px;">${esc(e.url)}</div>
        <button class="btn-ghost btn-sm" data-cel="renovar" data-tipo="${esc(e.tipo)}" title="El QR anterior deja de servir y se desconectan sus celulares">Renovar QR</button>
      </div>`).join("");

    const filas = s.dispositivos.length
      ? s.dispositivos.map((d) => `<tr><td>${esc(d.estacion)}</td><td>${esc(d.dispositivo)}</td><td>${esc(d.conectadoDesde)}</td>
          <td>${esc(d.ultimoUso)}</td><td class="num">${fmt(d.aceptados)} / ${fmt(d.escaneos)}</td>
          <td style="text-align:right;"><button class="btn-ghost btn-sm" data-cel="desconectar" data-id="${esc(d.id)}">Desconectar</button></td></tr>`).join("")
      : `<tr><td colspan="6" class="empty-state">Ningún celular conectado todavía. Escanea un QR de estación con la cámara del celular.</td></tr>`;

    panel.innerHTML = `
      <div class="panel-title-row">
        <div><h3 style="margin:0 0 4px;">Escaneo con celulares activo</h3>
        <p class="subtitle">Ceremonia: <strong>${esc(s.evento || "")}</strong> · Dirección: ${s.direcciones.map((d) => `<code>${esc(d)}</code>`).join(" · ") || "—"}</p></div>
        <button class="btn-secondary" data-cel="detener">Detener (desconecta a todos)</button>
      </div>
      ${s.error ? `<div class="aviso">${esc(s.error)}</div>` : ""}
      ${otraCeremonia ? `<div class="aviso">Los celulares están atendiendo <strong>${esc(s.evento)}</strong>, no la ceremonia seleccionada.
          <button class="btn-primary btn-sm" data-cel="iniciar" style="margin-left:8px;">Cambiar a “${esc(App.evento.nombre)}”</button></div>` : ""}
      <p class="hint" style="margin:8px 0;">Escanea con la cámara del celular el QR de la estación que le toca. El celular queda autorizado solo para esta ceremonia y hasta el final del día.</p>
      <div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(210px,1fr));gap:12px;">${tarjetas}</div>
      <h3 style="margin:18px 0 8px;">Celulares conectados</h3>
      <table class="data-table">
        <thead><tr><th>Estación</th><th>Celular</th><th>Conectado</th><th>Último escaneo</th><th class="num">Aceptados / escaneos</th><th></th></tr></thead>
        <tbody>${filas}</tbody>
      </table>
      ${this.ayuda()}`;
  },

  ayuda() {
    return `
      <details style="margin-top:14px;">
        <summary style="cursor:pointer;font-weight:600;">¿Cómo se conecta un celular?</summary>
        <ol class="hint" style="line-height:1.6;">
          <li>Conecta el celular a la <strong>misma red Wi-Fi</strong> que esta computadora (de preferencia un router propio del evento; el Wi-Fi de la universidad suele bloquear la conexión entre equipos).</li>
          <li>Abre la cámara del celular y apunta al <strong>QR de la estación</strong> que le toca; toca el enlace que aparece.</li>
          <li>El navegador mostrará un aviso de “conexión no privada” (es normal: el certificado lo crea esta computadora).
            En Chrome: <em>Configuración avanzada → Acceder al sitio</em>. En iPhone: <em>Mostrar detalles → visitar este sitio web</em>.</li>
          <li>Permite el uso de la cámara y pulsa <strong>Iniciar cámara</strong>. Si la cámara no abre, usa <strong>Tomar foto del QR</strong>.</li>
          <li>La primera vez, Windows puede preguntar si permite el acceso a la red: elige <strong>Redes privadas → Permitir</strong>.</li>
        </ol>
        <p class="hint">El celular no guarda datos de los graduados: solo ve el resultado de cada código durante unos segundos. Al cerrar la pestaña, pulsar “Salir” o desconectarlo aquí, deja de funcionar.</p>
      </details>`;
  },
};

function ligarCelulares() {
  const panel = $("#celPanel");
  if (!panel) return;
  panel.addEventListener("click", async (e) => {
    const b = e.target.closest("[data-cel]");
    if (!b) return;
    b.disabled = true;
    try {
      switch (b.dataset.cel) {
        case "iniciar":
          Celulares.estado = await ITT.api.iniciarMovil(App.eventoId);
          Toast.show("Escaneo con celulares activo.", "ok");
          break;
        case "detener":
          if (!(await confirmar("¿Detener el escaneo con celulares? Todos los celulares quedarán desconectados.", { titulo: "Detener", textoOk: "Detener", peligro: true }))) break;
          Celulares.estado = await ITT.api.detenerMovil();
          break;
        case "renovar":
          Celulares.estado = await ITT.api.renovarEstacionMovil(b.dataset.tipo);
          Toast.show("QR de estación renovado: el anterior ya no sirve.", "info");
          break;
        case "desconectar":
          Celulares.estado = await ITT.api.desconectarMovil(b.dataset.id);
          Toast.show("Celular desconectado.", "info");
          break;
      }
      Celulares.pintar();
    } catch (err) {
      Toast.show(err.message || String(err), "error", { ms: 8000 });
    } finally { b.disabled = false; }
  });
}