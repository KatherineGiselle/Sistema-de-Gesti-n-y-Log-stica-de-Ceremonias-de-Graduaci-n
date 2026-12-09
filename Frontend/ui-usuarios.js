const ROLES_TXT = { PRINCIPAL: "Principal", ADMINISTRADOR: "Administrador", OPERADOR: "Operador" };
const ACCIONES_TXT = {
  CONFIGURACION_INICIAL: "Configuración inicial", INICIO_SESION: "Inicio de sesión", CIERRE_SESION: "Cierre de sesión",
  INTENTO_FALLIDO: "Intento fallido", INTENTO_BLOQUEADO: "Intento con cuenta bloqueada", CUENTA_BLOQUEADA: "Cuenta bloqueada (5 intentos)",
  SESION_BLOQUEADA_INACTIVIDAD: "Bloqueo por inactividad", SESION_VENCIDA: "Sesión vencida (12 h)", DESBLOQUEO: "Desbloqueo",
  CAMBIO_CONTRASENA: "Cambio de contraseña", RECUPERACION: "Recuperación con clave", RECUPERACION_FALLIDA: "Recuperación fallida",
  CLAVE_RECUPERACION_NUEVA: "Nueva clave de recuperación", USUARIO_CREADO: "Usuario creado", USUARIO_REGISTRADO_INVITACION: "Registro con invitación",
  USUARIO_ACTUALIZADO: "Usuario modificado", CONTRASENA_RESTABLECIDA: "Contraseña restablecida", INVITACION_CREADA: "Invitación creada",
  INVITACION_REVOCADA: "Invitación revocada", INVITACION_INVALIDA: "Código de invitación inválido",
};
const fechaHora = (iso) => (iso ? new Date(iso).toLocaleString("es-MX", { dateStyle: "short", timeStyle: "short" }) : "—");
const chipRol = (rol) => `<span class="rol-chip ${esc(rol)}">${esc(ROLES_TXT[rol] || rol)}</span>`;

const Cfg = { tab: "cuenta" };

Views.configuracion = {
  async render() {
    const admin = !!USUARIO.esAdministrador;
    if (!admin && Cfg.tab !== "cuenta") Cfg.tab = "cuenta";
    $$(".cfg-tab").forEach((b) => {
      b.classList.toggle("hidden", b.dataset.cfg !== "cuenta" && !admin);
      b.classList.toggle("active", b.dataset.cfg === Cfg.tab);
    });
    ["cuenta", "usuarios", "invitaciones", "bitacora", "correo"].forEach((t) => $("#cfg-" + t).classList.toggle("hidden", t !== Cfg.tab));
    if (Cfg.tab === "cuenta") return pintarMiCuenta();
    if (Cfg.tab === "usuarios") return pintarUsuarios();
    if (Cfg.tab === "invitaciones") return pintarInvitaciones();
    if (Cfg.tab === "bitacora") return pintarBitacora();
    if (Cfg.tab === "correo") return pintarCorreoEnvio();
  },
};

function pintarMiCuenta() {
  const s = Auth.sesion || {};
  $("#cfg-cuenta").innerHTML = `
    <div class="cfg-grid">
      <div class="panel">
        <h3 style="margin-top:0;">Mi cuenta</h3>
        <p class="cfg-dato">Nombre: <strong>${esc(s.nombre)}</strong></p>
        <p class="cfg-dato">Usuario: <strong>${esc(s.usuario)}</strong></p>
        <label class="auth-campo" style="margin-top:10px;">Correo institucional<input id="mcCorreo" value="${esc(s.correo || "")}" placeholder="nombre@tectijuana.edu.mx" /></label>
        <button class="btn-secondary btn-sm" id="mcGuardarCorreo">Guardar correo</button>
        <div style="margin-top:12px;">${Auth.campoSaludo("mcSaludo", s.saludo || "NEUTRAL")}</div>
        <button class="btn-secondary btn-sm" id="mcGuardarSaludo">Guardar saludo</button>
        <p class="cfg-dato">Rol: ${chipRol(s.rol)}</p>
        ${s.rol === "PRINCIPAL" ? `<p class="hint">Eres la cuenta principal: nadie más puede cambiar tu contraseña, tu rol ni desactivarte.</p>
          <button class="btn-secondary btn-sm" id="cfgNuevaClave">Generar nueva clave de recuperación</button>` : ""}
      </div>
      <div class="panel">
        <h3 style="margin-top:0;">Cambiar mi contraseña</h3>
        <label class="auth-campo">Contraseña actual<input id="mcActual" type="password" autocomplete="current-password" maxlength="128" /></label>
        <label class="auth-campo">Contraseña nueva<input id="mcNueva" type="password" autocomplete="new-password" maxlength="128" /></label>
        <label class="auth-campo">Confirma la nueva<input id="mcConfirma" type="password" autocomplete="new-password" maxlength="128" /></label>
        <p class="hint">Mínimo 12 caracteres, combinando letras con números o símbolos, sin tu usuario ni tu nombre.</p>
        <button class="btn-primary" id="mcGuardar">Cambiar contraseña</button>
      </div>
    </div>`;
  $("#mcGuardarCorreo").addEventListener("click", async (e) => {
    e.target.disabled = true;
    try { Auth.sesion = await ITT.api.authCambiarMiCorreo({ correo: $("#mcCorreo").value }); USUARIO.correo = Auth.sesion.correo; Toast.show("Correo guardado.", "ok"); }
    catch (err) { Toast.show(err.message || String(err), "error"); }
    finally { e.target.disabled = false; }
  });
  $("#mcGuardarSaludo").addEventListener("click", async (e) => {
    e.target.disabled = true;
    try {
      Auth.sesion = await ITT.api.authCambiarMiSaludo({ saludo: $("#mcSaludo").value });
      USUARIO.saludo = Auth.sesion.saludo; USUARIO.bienvenida = Auth.sesion.bienvenida;
      const w = $("#welcomeTitle"); if (w) w.textContent = USUARIO.bienvenida;
      Toast.show("Saludo guardado: " + USUARIO.bienvenida, "ok");
    } catch (err) { Toast.show(err.message || String(err), "error"); }
    finally { e.target.disabled = false; }
  });
  $("#mcGuardar").addEventListener("click", async (e) => {
    e.target.disabled = true;
    try {
      const s2 = await ITT.api.authCambiarContrasena({ actual: $("#mcActual").value, nueva: $("#mcNueva").value, confirmacion: $("#mcConfirma").value });
      Auth.sesion = s2;
      ["mcActual", "mcNueva", "mcConfirma"].forEach((id) => ($("#" + id).value = ""));
      Toast.show("Contraseña cambiada.", "ok");
    } catch (err) { Toast.show(err.message || String(err), "error", { ms: 7000 }); }
    finally { e.target.disabled = false; }
  });
  const nuevaClave = $("#cfgNuevaClave");
  if (nuevaClave) nuevaClave.addEventListener("click", () => {
    Modal.abrir({
      titulo: "Nueva clave de recuperación",
      cuerpo: `<p class="hint" style="margin-top:0;">La clave anterior dejará de servir. Escribe tu contraseña para confirmar.</p>
        <label class="auth-campo">Contraseña<input id="ncContra" type="password" autocomplete="current-password" /></label>`,
      botones: [{ texto: "Cancelar" }, { texto: "Generar", clase: "btn-primary", onClick: async (ctx) => {
        const r = await ITT.api.authNuevaClaveRecuperacion({ contrasena: $("#ncContra", ctx.el).value });
        setTimeout(() => mostrarSecreto("Tu nueva clave de recuperación", r.claveRecuperacion,
          "Guárdala en papel, en un lugar seguro. Solo se muestra esta vez y sirve una sola vez."), 50);
      } }],
    });
  });
}

function mostrarSecreto(titulo, valor, explicacion) {
  Modal.abrir({
    titulo,
    cuerpo: `<p class="hint" style="margin-top:0;">${esc(explicacion)}</p><div class="auth-secreto">${esc(valor)}</div>
      <div class="auth-aviso">Por seguridad no se vuelve a mostrar. Entrégalo en persona; no lo mandes por correo ni redes sociales.</div>`,
    botones: [
      { texto: "Copiar", onClick: async () => { try { await navigator.clipboard.writeText(valor); Toast.show("Copiado.", "info", { ms: 1500 }); } catch (_) {} return false; } },
      { texto: "Listo", clase: "btn-primary" },
    ],
  });
}

async function pintarUsuarios() {
  const cont = $("#cfg-usuarios");
  let lista;
  try { lista = await ITT.api.getUsuarios(); }
  catch (e) { cont.innerHTML = `<p class="empty-state">${esc(e.message)}</p>`; return; }
  const yo = Auth.sesion ? Auth.sesion.id : null;
  cont.innerHTML = `
    <div class="panel table-scroll">
      <div class="panel-title-row">
        <div><h3 style="margin:0 0 4px;">Usuarios</h3><p class="subtitle">Administrador: hace todo, incluido dar de alta usuarios. Operador: ceremonias, graduados y escaneo.</p></div>
        <div class="header-actions"><button class="btn-secondary" data-u="invitar">Generar invitación</button><button class="btn-primary" data-u="crear">+ Crear usuario</button></div>
      </div>
      <table class="data-table">
        <thead><tr><th>Usuario</th><th>Nombre</th><th>Rol</th><th>Estado</th><th>Último acceso</th><th>Creado por</th><th></th></tr></thead>
        <tbody>${lista.map((u) => {
          const protegido = u.rol === "PRINCIPAL" || u.id === yo;
          const estado = !u.activo ? `<span class="badge mal">Desactivado</span>` : u.bloqueado ? `<span class="badge no">Bloqueado 15 min</span>`
            : u.debeCambiarContrasena ? `<span class="badge neutro">Contraseña temporal</span>` : `<span class="badge si">Activo</span>`;
          const rol = protegido ? chipRol(u.rol)
            : `<select data-rol="${u.id}"><option value="ADMINISTRADOR" ${u.rol === "ADMINISTRADOR" ? "selected" : ""}>Administrador</option><option value="OPERADOR" ${u.rol === "OPERADOR" ? "selected" : ""}>Operador</option></select>`;
          const acciones = protegido ? `<span class="hint">${u.rol === "PRINCIPAL" ? "Protegida" : "Tu cuenta"}</span>`
            : `<button class="btn-ghost btn-sm" data-restablecer="${u.id}" data-nombre="${esc(u.usuario)}">Restablecer contraseña</button>
               <button class="btn-ghost btn-sm" data-activo="${u.id}" data-valor="${u.activo ? "0" : "1"}" data-nombre="${esc(u.usuario)}">${u.activo ? "Desactivar" : "Activar"}</button>`;
          return `<tr><td><strong>${esc(u.usuario)}</strong></td><td>${esc(u.nombre)}${u.correo ? `<div class="hint" style="margin:0;">${esc(u.correo)}</div>` : ""}</td><td>${rol}</td><td>${estado}</td>
            <td class="nw">${fechaHora(u.ultimoAcceso)}</td><td>${esc(u.creadoPor || "—")}</td><td class="nw" style="text-align:right;">${acciones}</td></tr>`;
        }).join("")}</tbody>
      </table>
    </div>`;
}

function abrirCrearUsuario() {
  Modal.abrir({
    titulo: "Crear usuario",
    cuerpo: `<p class="hint" style="margin-top:0;">Se genera una contraseña temporal; la persona la cambia obligatoriamente al entrar por primera vez.</p>
      <label class="auth-campo">Nombre completo<input id="cuNombre" maxlength="120" /></label>
      <label class="auth-campo">Usuario<input id="cuUsuario" maxlength="40" autocapitalize="off" spellcheck="false" /></label>
      <label class="auth-campo">Correo institucional (opcional)<input id="cuCorreo" maxlength="150" placeholder="nombre@tectijuana.edu.mx" /></label>
      <label class="auth-campo">Rol<select id="cuRol"><option value="OPERADOR">Operador</option><option value="ADMINISTRADOR">Administrador</option></select></label>`,
    botones: [{ texto: "Cancelar" }, { texto: "Crear", clase: "btn-primary", onClick: async (ctx) => {
      const r = await ITT.api.crearUsuario({ nombreCompleto: $("#cuNombre", ctx.el).value, nombreUsuario: $("#cuUsuario", ctx.el).value, correo: $("#cuCorreo", ctx.el).value, rol: $("#cuRol", ctx.el).value });
      await pintarUsuarios();
      setTimeout(() => mostrarSecreto(`Contraseña temporal de ${r.usuario}`, r.contrasenaTemporal,
        "Entrégasela a la persona. Al entrar por primera vez deberá crear su propia contraseña."), 50);
    } }],
  });
}

function abrirInvitacion() {
  Modal.abrir({
    titulo: "Generar invitación",
    cuerpo: `<p class="hint" style="margin-top:0;">La persona crea ella misma su usuario y contraseña con este código (en la pantalla de inicio: “Tengo un código de invitación”). Es de un solo uso.</p>
      <label class="auth-campo">Rol<select id="ivRol"><option value="OPERADOR">Operador</option><option value="ADMINISTRADOR">Administrador</option></select></label>
      <label class="auth-campo">Vigencia<select id="ivHoras"><option value="24">24 horas</option><option value="48" selected>48 horas</option><option value="72">3 días</option><option value="168">7 días</option></select></label>
      <label class="auth-campo">Nota (para quién es)<input id="ivNota" maxlength="120" placeholder="Ej. Coordinador de ceremonias 2027" /></label>`,
    botones: [{ texto: "Cancelar" }, { texto: "Generar", clase: "btn-primary", onClick: async (ctx) => {
      const r = await ITT.api.crearInvitacion({ rol: $("#ivRol", ctx.el).value, horas: +$("#ivHoras", ctx.el).value, nota: $("#ivNota", ctx.el).value });
      if (Cfg.tab === "invitaciones") await pintarInvitaciones();
      setTimeout(() => mostrarSecreto("Código de invitación", r.codigo,
        `Válido hasta ${fechaHora(r.venceEn)} para crear un usuario ${ROLES_TXT[r.rol] || r.rol}.`), 50);
    } }],
  });
}

async function pintarInvitaciones() {
  const cont = $("#cfg-invitaciones");
  let lista;
  try { lista = await ITT.api.getInvitaciones(); }
  catch (e) { cont.innerHTML = `<p class="empty-state">${esc(e.message)}</p>`; return; }
  const estados = { vigente: `<span class="badge si">Vigente</span>`, usada: `<span class="badge neutro">Usada</span>`, vencida: `<span class="badge no">Vencida</span>`, revocada: `<span class="badge mal">Revocada</span>` };
  cont.innerHTML = `
    <div class="panel table-scroll">
      <div class="panel-title-row">
        <div><h3 style="margin:0 0 4px;">Invitaciones</h3><p class="subtitle">Los códigos no se guardan: solo se muestran una vez al generarlos.</p></div>
        <button class="btn-primary" data-u="invitar">Generar invitación</button>
      </div>
      <table class="data-table">
        <thead><tr><th>Rol</th><th>Nota</th><th>Creada por</th><th>Creada</th><th>Vence</th><th>Estado</th><th>Usada por</th><th></th></tr></thead>
        <tbody>${lista.length ? lista.map((i) => `<tr><td>${chipRol(i.rol)}</td><td>${esc(i.nota || "—")}</td><td>${esc(i.creadaPor)}</td>
          <td class="nw">${fechaHora(i.creadaEn)}</td><td class="nw">${fechaHora(i.venceEn)}</td><td>${estados[i.estado] || esc(i.estado)}</td>
          <td>${esc(i.usadaPor || "—")}</td><td style="text-align:right;">${i.estado === "vigente" ? `<button class="btn-ghost btn-sm" data-revocar="${i.id}">Revocar</button>` : ""}</td></tr>`).join("")
          : `<tr><td colspan="8" class="empty-state">Aún no hay invitaciones.</td></tr>`}</tbody>
      </table>
    </div>`;
}

async function pintarBitacora() {
  const cont = $("#cfg-bitacora");
  let lista;
  try { lista = await ITT.api.getBitacora(300); }
  catch (e) { cont.innerHTML = `<p class="empty-state">${esc(e.message)}</p>`; return; }
  const alerta = new Set(["INTENTO_FALLIDO", "INTENTO_BLOQUEADO", "CUENTA_BLOQUEADA", "RECUPERACION_FALLIDA", "INVITACION_INVALIDA"]);
  cont.innerHTML = `
    <div class="panel table-scroll tall">
      <h3 style="margin-top:0;">Bitácora de seguridad</h3>
      <table class="data-table compacta">
        <thead><tr><th>Fecha</th><th>Usuario</th><th>Acción</th><th>Detalle</th><th>Equipo</th></tr></thead>
        <tbody>${lista.map((b) => `<tr><td class="nw">${fechaHora(b.fecha)}</td><td>${esc(b.usuario || "—")}</td>
          <td>${alerta.has(b.accion) ? `<span class="badge mal">${esc(ACCIONES_TXT[b.accion] || b.accion)}</span>` : esc(ACCIONES_TXT[b.accion] || b.accion)}</td>
          <td>${esc(b.detalle || "")}</td><td>${esc(b.equipo || "")}</td></tr>`).join("") || `<tr><td colspan="5" class="empty-state">Sin registros.</td></tr>`}</tbody>
      </table>
    </div>`;
}

function ligarUsuarios() {
  $$(".cfg-tab").forEach((b) => b.addEventListener("click", () => { Cfg.tab = b.dataset.cfg; Views.configuracion.render(); }));
  $("#view-configuracion").addEventListener("click", async (e) => {
    const t = e.target.closest("[data-u],[data-restablecer],[data-activo],[data-revocar]");
    if (!t) return;
    try {
      if (t.dataset.u === "crear") return abrirCrearUsuario();
      if (t.dataset.u === "invitar") return abrirInvitacion();
      if (t.dataset.restablecer) {
        if (!(await confirmar(`¿Restablecer la contraseña de ${t.dataset.nombre}? Se le dará una contraseña temporal y deberá cambiarla al entrar.`, { titulo: "Restablecer contraseña", textoOk: "Restablecer" }))) return;
        const r = await ITT.api.restablecerContrasena(t.dataset.restablecer);
        await pintarUsuarios();
        mostrarSecreto(`Contraseña temporal de ${r.usuario}`, r.contrasenaTemporal, "Entrégasela a la persona en persona. Deberá cambiarla al entrar.");
      }
      if (t.dataset.activo) {
        const activar = t.dataset.valor === "1";
        if (!activar && !(await confirmar(`¿Desactivar a ${t.dataset.nombre}? Ya no podrá iniciar sesión.`, { titulo: "Desactivar usuario", textoOk: "Desactivar", peligro: true }))) return;
        await ITT.api.actualizarUsuario(t.dataset.activo, { activo: activar });
        Toast.show(activar ? "Usuario activado." : "Usuario desactivado.", "ok");
        await pintarUsuarios();
      }
      if (t.dataset.revocar) {
        await ITT.api.revocarInvitacion(t.dataset.revocar);
        Toast.show("Invitación revocada.", "info");
        await pintarInvitaciones();
      }
    } catch (err) { Toast.show(err.message || String(err), "error", { ms: 7000 }); }
  });
  $("#view-configuracion").addEventListener("change", async (e) => {
    const id = e.target.dataset && e.target.dataset.rol;
    if (!id) return;
    try { await ITT.api.actualizarUsuario(id, { rol: e.target.value }); Toast.show("Rol actualizado.", "ok"); }
    catch (err) { Toast.show(err.message || String(err), "error"); await pintarUsuarios(); }
  });
}