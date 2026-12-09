async function pintarCorreoEnvio() {
  const cont = $("#cfg-correo");
  const turno = (pintarCorreoEnvio.turno = (pintarCorreoEnvio.turno || 0) + 1);
  let cfg;
  try { cfg = await ITT.api.getCorreoConfig(); }
  catch (e) { if (turno === pintarCorreoEnvio.turno) cont.innerHTML = `<p class="empty-state">${esc(e.message)}</p>`; return; }
  if (turno !== pintarCorreoEnvio.turno) return;   
  const ms = cfg.proveedor === "MICROSOFT";
  const estado = cfg.listoEnEstaComputadora
    ? `<span class="badge si">Conectado</span> <strong>${esc(cfg.cuentaConectada || cfg.correoRemitente || "")}</strong> <span class="hint">en esta computadora${cfg.conectadoEn ? " desde " + fechaHora(cfg.conectadoEn) : ""}</span>`
    : cfg.equipoConectado
      ? `<span class="badge no">No conectado aquí</span> <span class="hint">Se conectó en la computadora «${esc(cfg.equipoConectado)}». Para enviar desde esta, vuelve a conectarlo.</span>`
      : `<span class="badge no">Sin conectar</span> <span class="hint">Configura el correo maestro para poder enviar las invitaciones.</span>`;

  cont.innerHTML = `
    <div class="cfg-grid">
      <div class="panel">
        <h3 style="margin-top:0;">Correo maestro</h3>
        <p class="cfg-dato">${estado}</p>
        <p class="hint">Desde esta cuenta se envía a cada graduado su correo individual con sus boletos QR.</p>
        <label class="auth-campo">¿Cómo se conecta?
          <select id="ccProveedor">
            <option value="MICROSOFT" ${ms ? "selected" : ""}>Microsoft 365 / Outlook institucional (recomendado)</option>
            <option value="SMTP" ${!ms ? "selected" : ""}>SMTP: Gmail / Google Workspace u otro servidor</option>
          </select></label>

        <div id="ccMicrosoft" ${ms ? "" : "hidden"}>
          <label class="auth-campo">Id. de aplicación (cliente) — lo da TI<input id="ccApp" value="${esc(cfg.msIdAplicacion || "")}" placeholder="00000000-0000-0000-0000-000000000000" spellcheck="false" /></label>
          <label class="auth-campo">Inquilino (Id. de directorio o dominio)<input id="ccInquilino" value="${esc(cfg.msInquilino || "organizations")}" spellcheck="false" /></label>
          <div id="ccCodigo"></div>
        </div>

        <div id="ccSmtp" ${ms ? "hidden" : ""}>
          <label class="auth-campo">Correo remitente<input id="ccRemitente" value="${esc(cfg.correoRemitente || USUARIO.correo || "")}" placeholder="ceremonias@tectijuana.edu.mx" /></label>
          <label class="auth-campo">Servidor SMTP<input id="ccServidor" value="${esc(cfg.smtpServidor || "smtp.gmail.com")}" spellcheck="false" /></label>
          <label class="auth-campo">Puerto<input id="ccPuerto" type="number" value="${cfg.smtpPuerto || 587}" /></label>
          <label class="auth-campo">Usuario (normalmente el mismo correo)<input id="ccUsuario" value="${esc(cfg.smtpUsuario || "")}" spellcheck="false" /></label>
          <label class="auth-campo">Contraseña de aplicación<input id="ccContra" type="password" autocomplete="new-password" placeholder="${cfg.listoEnEstaComputadora && !ms ? "•••••• (guardada; escribe solo para cambiarla)" : "16 letras que da Google"}" /></label>
          <p class="hint">Gmail: activa la verificación en 2 pasos y crea una «contraseña de aplicación» en myaccount.google.com → Seguridad. Usa el puerto 587.</p>
        </div>

        <div style="display:flex;gap:8px;flex-wrap:wrap;margin-top:8px;">
          <button class="btn-primary" id="ccGuardar">Guardar</button>
          <button class="btn-secondary" id="ccConectar" ${ms ? "" : "hidden"}>Conectar cuenta de Microsoft</button>
          <button class="btn-ghost" id="ccDesconectar">Desconectar de esta computadora</button>
        </div>
      </div>

      <div class="panel">
        <h3 style="margin-top:0;">Datos del envío</h3>
        <label class="auth-campo">Nombre que verán los graduados<input id="ccNombre" value="${esc(cfg.nombreRemitente || "")}" maxlength="120" /></label>
        <label class="auth-campo">Correo para respuestas (opcional)<input id="ccRespuesta" value="${esc(cfg.correoRespuesta || "")}" placeholder="coordinacion@tectijuana.edu.mx" /></label>
        <label class="auth-campo">Correo de alumnos cuando el Excel no lo trae<input id="ccPlantilla" value="${esc(cfg.plantillaCorreoAlumno || "")}" spellcheck="false" /></label>
        <p class="hint" id="ccEjemplo"></p>
        <label class="auth-campo">Pausa entre correos (segundos)<input id="ccPausa" type="number" min="1" max="60" step="0.5" value="${cfg.segundosEntreCorreos}" /></label>
        <p class="hint">Microsoft acepta unos 30 correos por minuto: 2.5 s es seguro (160 graduados ≈ 7 minutos).</p>
        <hr style="border:0;border-top:1px solid #e3e7ef;margin:14px 0;" />
        <h3 style="margin-top:0;">Correo de prueba</h3>
        <p class="hint">Llega un ejemplo con QR <strong>falsos</strong> (marcados como no válidos) para revisar cómo se ve.</p>
        <div style="display:flex;gap:8px;"><input id="ccPara" style="flex:1;padding:9px;border-radius:8px;border:1px solid #cdd3e0;" value="${esc(USUARIO.correo || "")}" placeholder="tu correo" />
          <button class="btn-secondary" id="ccProbar">Enviar prueba</button></div>
      </div>
    </div>
    <details class="panel" style="margin-top:16px;">
      <summary style="cursor:pointer;font-weight:600;">Instrucciones para TI (Microsoft 365): registrar la aplicación una sola vez</summary>
      <ol class="hint" style="line-height:1.7;">
        <li>En <strong>Microsoft Entra ID → Registros de aplicaciones → Nuevo registro</strong>: nombre «Ceremonias de Graduación ITT», cuentas <em>solo de este directorio</em>. No requiere URI de redirección.</li>
        <li>En <strong>Autenticación</strong>: «Permitir flujos de cliente público» = <strong>Sí</strong>.</li>
        <li>En <strong>Permisos de API → Microsoft Graph → Permisos delegados</strong>: <code>Mail.Send</code>, <code>User.Read</code> y <code>offline_access</code>; luego «Conceder consentimiento de administrador».</li>
        <li>Copiar el <strong>Id. de aplicación (cliente)</strong> y el <strong>Id. de directorio (inquilino)</strong> y escribirlos aquí.</li>
      </ol>
      <p class="hint">No se usa la contraseña de la cuenta: la persona inicia sesión una vez en microsoft.com/devicelogin y el permiso queda cifrado en esta computadora. Así sigue funcionando cuando Microsoft desactive el SMTP básico (finales de 2026).</p>
    </details>`;

  const ejemplo = () => {
    const p = $("#ccPlantilla").value.trim();
    $("#ccEjemplo").textContent = p.includes("{control}") ? `Ejemplo: No. de control 21212345 → ${p.replace("{control}", "21212345").toLowerCase()}` : "Debe incluir {control}, por ejemplo L{control}@tectijuana.edu.mx";
  };
  ejemplo();
  $("#ccPlantilla").addEventListener("input", ejemplo);
  $("#ccProveedor").addEventListener("change", (e) => {
    const m = e.target.value === "MICROSOFT";
    $("#ccMicrosoft").hidden = !m; $("#ccSmtp").hidden = m; $("#ccConectar").hidden = !m;
  });

  const datos = () => {
    const d = {
      proveedor: $("#ccProveedor").value, nombreRemitente: $("#ccNombre").value, correoRespuesta: $("#ccRespuesta").value,
      plantillaCorreoAlumno: $("#ccPlantilla").value, segundosEntreCorreos: Number($("#ccPausa").value),
      msIdAplicacion: $("#ccApp").value, msInquilino: $("#ccInquilino").value,
    };
    if (d.proveedor === "SMTP") {
      Object.assign(d, { correoRemitente: $("#ccRemitente").value, smtpServidor: $("#ccServidor").value, smtpPuerto: Number($("#ccPuerto").value), smtpUsuario: $("#ccUsuario").value });
      if ($("#ccContra").value) d.smtpContrasena = $("#ccContra").value;
    }
    return d;
  };
  const accion = (id, fn) => $(id).addEventListener("click", async (e) => {
    e.target.disabled = true;
    try { await fn(); } catch (err) { Toast.show(err.message || String(err), "error", { ms: 9000 }); }
    finally { if (e.target.isConnected) e.target.disabled = false; }
  });
  accion("#ccGuardar", async () => { await ITT.api.guardarCorreoConfig(datos()); Toast.show("Configuración guardada.", "ok"); await pintarCorreoEnvio(); });
  accion("#ccDesconectar", async () => {
    if (!(await confirmar("¿Borrar la contraseña o el permiso del correo guardados en esta computadora? Ya no se podrá enviar hasta volver a conectarlo.", { titulo: "Desconectar correo", textoOk: "Desconectar", peligro: true }))) return;
    await ITT.api.desconectarCorreo(); Toast.show("Correo desconectado de esta computadora.", "info"); await pintarCorreoEnvio();
  });
  accion("#ccProbar", async () => {
    const r = await ITT.api.probarCorreo({ para: $("#ccPara").value });
    Toast.show(`Correo de prueba enviado a ${r.para}. Revisa tu bandeja (y la carpeta de spam).`, "ok", { ms: 8000 });
  });
  accion("#ccConectar", async () => {
    await ITT.api.guardarCorreoConfig(datos());
    const r = await ITT.api.conectarMicrosoft();
    mostrarCodigoMicrosoft(r);
  });
}

function mostrarCodigoMicrosoft(r) {
  const caja = $("#ccCodigo");
  if (!caja) return;
  caja.innerHTML = `
    <div class="auth-aviso" style="margin:8px 0;">
      <strong>Inicia sesión con la cuenta que enviará las invitaciones:</strong><br>
      1) En tu navegador abre <code>${esc(r.enlace)}</code><br>
      2) Escribe este código: <div class="auth-secreto" style="margin:8px 0;">${esc(r.codigo)}</div>
      3) Acepta el permiso para enviar correos. Esta pantalla se actualiza sola.
      <p class="hint" id="ccCodigoEstado" style="margin:6px 0 0;">Esperando a que inicies sesión…</p>
    </div>`;
  clearInterval(mostrarCodigoMicrosoft._t);
  mostrarCodigoMicrosoft._t = setInterval(async () => {
    let e;
    try { e = await ITT.api.estadoMicrosoft(); } catch (_) { return; }
    if (e.estado === "esperando") return;
    clearInterval(mostrarCodigoMicrosoft._t);
    if (e.estado === "conectado") { Toast.show(e.mensaje, "ok", { ms: 6000 }); await pintarCorreoEnvio(); }
    else { const s = $("#ccCodigoEstado"); if (s) { s.textContent = e.mensaje; s.style.color = "#c0283f"; } }
  }, 3000);
}

const ESTADOS_CORREO = {
  ENVIADO: `<span class="badge si">Enviado</span>`, ERROR: `<span class="badge mal">Error</span>`,
  PENDIENTE: `<span class="badge neutro">Pendiente</span>`, SIN_CORREO: `<span class="badge no">Sin correo</span>`,
};

const Correos = {
  datos: null, progreso: null, timer: null,

  async entrar() { await this.cargar(); },
  salir() { clearInterval(this.timer); this.timer = null; },

  async cargar() {
    const cont = $("#correosPanel");
    if (!App.evento) { cont.innerHTML = `<p class="empty-state">No hay ceremonias. Crea una en el módulo Eventos.</p>`; return; }
    try {
      const [d, p] = await Promise.all([ITT.api.getCorreosEvento(App.eventoId), ITT.api.getProgresoCorreo()]);
      this.datos = d; this.progreso = p;
      this.pintar();
      if (p.enCurso) this.vigilar();
    } catch (e) { cont.innerHTML = `<p class="empty-state">${esc(e.message)}</p>`; }
  },

  vigilar() {
    clearInterval(this.timer);
    this.timer = setInterval(async () => {
      try {
        const p = await ITT.api.getProgresoCorreo();
        const termino = this.progreso && this.progreso.enCurso && !p.enCurso;
        this.progreso = p;
        if (termino) { clearInterval(this.timer); Toast.show(p.mensaje, p.errores ? "error" : "ok", { ms: 9000 }); await this.cargar(); }
        else this.pintarProgreso();
      } catch (_) {}
    }, 2000);
  },

  pintarProgreso() {
    const p = this.progreso, caja = $("#correosProgreso");
    if (!caja || !p) return;
    if (!p.enCurso && !p.mensaje) { caja.innerHTML = ""; return; }
    const pct = p.total ? Math.round((p.procesados / p.total) * 100) : 0;
    caja.innerHTML = `
      <div class="panel" style="margin:12px 0;">
        <div style="display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap;">
          <strong>${p.enCurso ? `Enviando “${esc(p.evento)}”…` : "Último envío"}</strong>
          <span>${fmt(p.procesados)} / ${fmt(p.total)} · <span style="color:#18803f;">${fmt(p.enviados)} enviados</span>${p.errores ? ` · <span style="color:#c0283f;">${fmt(p.errores)} con error</span>` : ""}</span>
          ${p.enCurso ? `<button class="btn-ghost btn-sm" data-c="detener">Detener</button>` : ""}
        </div>
        <div class="progress-bar-track" style="margin:8px 0;height:10px;background:#e8ecf3;border-radius:6px;overflow:hidden;"><div class="progress-bar-fill" style="height:100%;width:${pct}%;background:#17233d;"></div></div>
        <p class="hint" style="margin:0;">${esc(p.enCurso && p.actual ? "Ahora: " + p.actual + " · " : "")}${esc(p.mensaje || "")}</p>
      </div>`;
  },

  pintar() {
    const d = this.datos, p = this.progreso || {};
    const ocupado = !!p.enCurso;
    const sinCorreo = d.graduados.filter((g) => g.estado === "SIN_CORREO").length;
    $("#correosPanel").innerHTML = `
      <div class="panel">
        <div class="panel-title-row">
          <div><h3 style="margin:0 0 4px;">Invitaciones por correo — ${esc(App.evento.nombre)}</h3>
          <p class="subtitle">Cada graduado recibe un correo individual con sus boletos QR (graduado, invitados y prioritario si aplica). Los QR se generan solos antes de enviar.</p></div>
          <div class="header-actions">
            <button class="btn-primary" data-c="pendientes" ${ocupado || !d.pendientes ? "disabled" : ""}>Enviar a pendientes (${fmt(d.pendientes)})</button>
            <button class="btn-secondary" data-c="errores" ${ocupado || !d.errores ? "disabled" : ""}>Reintentar errores (${fmt(d.errores)})</button>
            <button class="btn-ghost" data-c="todos" ${ocupado || !d.conCorreo ? "disabled" : ""}>Reenviar a todos</button>
          </div>
        </div>
        <div class="chips" style="display:flex;gap:8px;flex-wrap:wrap;margin:8px 0;">
          <span class="badge neutro">Graduados: ${fmt(d.total)}</span><span class="badge si">Enviados: ${fmt(d.enviados)}</span>
          <span class="badge neutro">Pendientes: ${fmt(d.pendientes)}</span><span class="badge mal">Con error: ${fmt(d.errores)}</span>
          ${sinCorreo ? `<span class="badge no">Sin correo: ${fmt(sinCorreo)}</span>` : ""}
        </div>
        <div id="correosProgreso"></div>
        <div class="table-scroll tall">
        <table class="data-table compacta">
          <thead><tr><th>Graduado</th><th>Carrera</th><th>Correo</th><th class="num">Invitados</th><th>Estado</th><th>Último envío</th><th></th></tr></thead>
          <tbody>${d.graduados.map((g) => `<tr>
            <td><strong>${esc(g.nombre)}</strong>${g.asiento ? `<div class="hint" style="margin:0;">Asiento ${esc(g.asiento)}</div>` : ""}</td>
            <td>${esc(g.carrera)}</td>
            <td>${g.correo ? esc(g.correo) : "—"}${g.correoGenerado ? `<div class="hint" style="margin:0;">armado con el No. de control</div>` : ""}</td>
            <td class="num">${fmt(g.invitados)}${g.prioritarios ? ` + ${fmt(g.prioritarios)} prior.` : ""}</td>
            <td>${ESTADOS_CORREO[g.estado] || esc(g.estado)}${g.estado === "ERROR" && g.detalle ? `<div class="hint" style="margin:0;max-width:260px;">${esc(g.detalle)}</div>` : ""}</td>
            <td class="nw">${g.ultimoEnvio ? fechaHora(g.ultimoEnvio) : "—"}${g.envios > 1 ? `<div class="hint" style="margin:0;">${g.envios} envíos</div>` : ""}</td>
            <td class="nw" style="text-align:right;">
              <button class="btn-ghost btn-sm" data-vista="${g.id}">Vista previa</button>
              <button class="btn-ghost btn-sm" data-editar="${g.id}">Correo</button>
              <button class="btn-ghost btn-sm" data-uno="${g.id}" ${ocupado || !g.correo ? "disabled" : ""}>${g.estado === "ENVIADO" ? "Reenviar" : "Enviar"}</button>
            </td></tr>`).join("") || `<tr><td colspan="7" class="empty-state">Esta ceremonia aún no tiene graduados.</td></tr>`}</tbody>
        </table></div>
      </div>`;
    this.pintarProgreso();
  },

  async enviar(modo, ids) {
    const r = await ITT.api.enviarCorreos(App.eventoId, { modo, ids });
    this.progreso = r; this.pintar(); this.vigilar();
    Toast.show(`Enviando ${fmt(r.total)} correo(s)… puedes seguir usando el sistema.`, "info", { ms: 5000 });
  },

  async vistaPrevia(id) {
    const v = await ITT.api.vistaPreviaCorreo(id);
    const w = window.open("", "_blank", "width=820,height=1000");
    if (!w) return Toast.show("No se pudo abrir la vista previa.", "error");
    w.document.open(); w.document.write(v.html); w.document.close();
    w.document.body.insertAdjacentHTML("afterbegin", `<div style="position:sticky;top:0;z-index:10;background:#fff8e6;border-bottom:1px solid #e0c27a;padding:8px 12px;font:13px Arial,sans-serif;color:#5a4300;">
      <strong>Vista previa</strong> · Para: ${esc(v.para)} · Asunto: ${esc(v.asunto)}</div>`);
    w.focus();
  },

  editarCorreo(id) {
    const g = this.datos.graduados.find((x) => x.id === id);
    Modal.abrir({
      titulo: "Correo del graduado",
      cuerpo: `<p class="hint" style="margin-top:0;">${esc(g.nombre)} · ${esc(g.carrera)}${g.numControl ? " · No. control " + esc(g.numControl) : ""}</p>
        <label class="auth-campo">Correo institucional<input id="ecCorreo" value="${esc(g.correoGenerado ? "" : g.correo || "")}" placeholder="${esc(g.correoGenerado ? g.correo : "alumno@tectijuana.edu.mx")}" /></label>
        <p class="hint">Déjalo vacío para usar el que se arma con el número de control.</p>`,
      botones: [{ texto: "Cancelar" }, { texto: "Guardar", clase: "btn-primary", onClick: async (ctx) => {
        await ITT.api.cambiarCorreoGraduado(id, $("#ecCorreo", ctx.el).value);
        Toast.show("Correo actualizado.", "ok");
        await this.cargar();
      } }],
    });
  },
};

function ligarCorreos() {
  const panel = $("#correosPanel");
  if (!panel) return;
  panel.addEventListener("click", async (e) => {
    const b = e.target.closest("[data-c],[data-vista],[data-editar],[data-uno]");
    if (!b) return;
    try {
      if (b.dataset.vista) return await Correos.vistaPrevia(+b.dataset.vista);
      if (b.dataset.editar) return Correos.editarCorreo(+b.dataset.editar);
      if (b.dataset.uno) {
        const g = Correos.datos.graduados.find((x) => x.id === +b.dataset.uno);
        if (g.estado === "ENVIADO" && !(await confirmar(`${g.nombre} ya recibió su correo. ¿Enviárselo otra vez a ${g.correo}?`, { titulo: "Reenviar", textoOk: "Reenviar" }))) return;
        return await Correos.enviar("seleccion", [g.id]);
      }
      const c = b.dataset.c;
      if (c === "detener") { await ITT.api.detenerCorreos(); Toast.show("Deteniendo el envío…", "info"); return; }
      if (c === "todos" && !(await confirmar("¿Reenviar el correo a TODOS los graduados de esta ceremonia, incluso a quienes ya lo recibieron?", { titulo: "Reenviar a todos", textoOk: "Reenviar a todos", peligro: true }))) return;
      if (c === "pendientes" && !(await confirmar(`Se enviará el correo con sus boletos a ${Correos.datos.pendientes} graduado(s) de “${App.evento.nombre}”. ¿Continuar?`, { titulo: "Enviar invitaciones", textoOk: "Enviar" }))) return;
      await Correos.enviar(c);
    } catch (err) { Toast.show(err.message || String(err), "error", { ms: 9000 }); }
  });
}