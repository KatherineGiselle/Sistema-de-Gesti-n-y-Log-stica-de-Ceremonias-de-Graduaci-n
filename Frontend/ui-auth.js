const Auth = {
  sesion: null,
  _resolver: null,
  _ultimaActividad: 0,

  async iniciar() {
    let estado;
    try { estado = await ITT.api.authEstado(); }
    catch (e) { this.pantallaError(e.message || String(e)); return new Promise(() => {}); }

    const listo = new Promise((ok) => (this._resolver = ok));
    if (!estado.configurado) this.pantallaCrearPrincipal();
    else if (!estado.sesion) this.pantallaLogin();
    else this.aplicar(estado.sesion);
    this.vigilar();
    return listo;
  },

  aplicar(sesion) {
    this.sesion = sesion;
    if (sesion.bloqueada) return this.pantallaBloqueada();
    if (sesion.debeCambiarContrasena) return this.pantallaCambioObligatorio();
    USUARIO.nombre = sesion.nombre; USUARIO.usuario = sesion.usuario; USUARIO.rol = sesion.rol; USUARIO.esAdministrador = sesion.esAdministrador; USUARIO.correo = sesion.correo || "";
    USUARIO.saludo = sesion.saludo || "NEUTRAL"; USUARIO.bienvenida = sesion.bienvenida || "¡Te damos la bienvenida!";
    const n = $("#userName"); if (n) n.textContent = sesion.nombre;
    const w = $("#welcomeTitle"); if (w) w.textContent = USUARIO.bienvenida;
    this.ocultar();
    if (this._resolver) { const r = this._resolver; this._resolver = null; r(sesion); }
  },

  perdida(codigo) {
    if (codigo === "SESION_BLOQUEADA") { if (!this.visible()) this.pantallaBloqueada(); return; }
    if (codigo === "CAMBIAR_CONTRASENA") { if (!this.visible()) this.pantallaCambioObligatorio(); return; }
    if (!this._recargando) { this._recargando = true; location.reload(); }
  },

  async cerrarSesion() {
    if (!(await confirmar("¿Cerrar la sesión? Tendrás que escribir tu usuario y contraseña para volver a entrar.", { titulo: "Cerrar sesión", textoOk: "Cerrar sesión" }))) return;
    try { await ITT.api.authLogout(); } catch (_) { /* se recarga de todos modos */ }
    location.reload();
  },

  vigilar() {
    if (this._vigilando) return; this._vigilando = true;
    const aviso = () => {
      const ahora = Date.now();
      if (!this.sesion || this.visible() || ahora - this._ultimaActividad < 60000) return;
      this._ultimaActividad = ahora;
      ITT.api.authActividad().catch(() => {});
    };
    ["mousedown", "keydown", "wheel", "touchstart"].forEach((t) => document.addEventListener(t, aviso, { passive: true, capture: true }));
    setInterval(async () => {
      if (!this.sesion || this.visible()) return;
      try {
        const e = await ITT.api.authEstado();
        if (!e.sesion) this.perdida("SIN_SESION");
        else if (e.sesion.bloqueada) this.pantallaBloqueada();
      } catch (_) {}
    }, 60000);
  },

  raiz() { return document.getElementById("authRoot"); },
  visible() { const r = this.raiz(); return r && !r.classList.contains("hidden"); },
  ocultar() { const r = this.raiz(); r.classList.add("hidden"); r.innerHTML = ""; },

  pintar(html, alMontar) {
    const r = this.raiz();
    r.innerHTML = `<div class="auth-tarjeta" role="dialog" aria-modal="true">
      <div class="auth-marca"><img class="logo-galgo" src="assets/galgo.png" alt="" /><div><strong>Sistema de Gestión y Logística de Ceremonias de Graduación</strong><span>Teatro Cala-Fórnix · ITT</span></div></div>
      ${html}
      <div class="auth-pie">Por seguridad, la sesión se bloquea tras 30 minutos sin uso.</div></div>`;
    r.classList.remove("hidden");
    r.querySelectorAll(".auth-ver").forEach((b) => b.addEventListener("click", () => {
      const i = b.parentElement.querySelector("input"); const ver = i.type === "password";
      i.type = ver ? "text" : "password"; b.textContent = ver ? "Ocultar" : "Mostrar";
    }));
    if (alMontar) alMontar(r);
    const primero = r.querySelector("input:not([type=checkbox])"); if (primero) primero.focus();
  },

  campoSaludo(id, valor = "NEUTRAL") {
    const op = (v, t) => `<option value="${v}"${v === valor ? " selected" : ""}>${t}</option>`;
    return `<label class="auth-campo">¿Cómo quieres que te salude el sistema?<select id="${id}">
      ${op("BIENVENIDO", "¡Bienvenido!")}${op("BIENVENIDA", "¡Bienvenida!")}${op("NEUTRAL", "¡Te damos la bienvenida!")}</select></label>`;
  },

  campo(id, etiqueta, { tipo = "text", auto = "off", valor = "", max = 128 } = {}) {
    if (tipo === "password")
      return `<label class="auth-campo">${etiqueta}<span class="auth-contra"><input id="${id}" type="password" autocomplete="${auto}" maxlength="${max}" /><button type="button" class="auth-ver">Mostrar</button></span></label>`;
    return `<label class="auth-campo">${etiqueta}<input id="${id}" type="${tipo}" autocomplete="${auto}" maxlength="${max}" value="${esc(valor)}" spellcheck="false" autocapitalize="off" /></label>`;
  },

  reglas() {
    return `<ul class="auth-reglas" id="authReglas">
      <li data-r="largo">Al menos 12 caracteres</li>
      <li data-r="tipos">Combina letras con números o símbolos</li>
      <li data-r="usuario">No contiene tu usuario ni tu nombre</li>
      <li data-r="igual">La confirmación coincide</li></ul>`;
  },

  ligarReglas(r, idContra, idConfirma, idUsuario, idNombre) {
    const revisar = () => {
      const c = $("#" + idContra, r).value, k = $("#" + idConfirma, r).value;
      const u = idUsuario ? ($("#" + idUsuario, r).value || "").trim().toLowerCase() : (this.sesion ? this.sesion.usuario.toLowerCase() : "");
      const nombre = idNombre ? $("#" + idNombre, r).value : (this.sesion ? this.sesion.nombre : "");
      const tipos = (/[A-Za-zÁÉÍÓÚÑáéíóúñü]/.test(c) ? 1 : 0) + (/\d/.test(c) ? 1 : 0) + (/[^A-Za-z0-9ÁÉÍÓÚÑáéíóúñü]/.test(c) ? 1 : 0);
      const partes = (nombre || "").toLowerCase().split(/\s+/).filter((p) => p.length >= 4);
      const contieneNombre = (u.length >= 3 && c.toLowerCase().includes(u)) || partes.some((p) => c.toLowerCase().includes(p));
      const marcar = (k2, ok) => { const li = $(`#authReglas [data-r="${k2}"]`, r); if (li) li.classList.toggle("cumple", ok); };
      marcar("largo", c.length >= 12); marcar("tipos", tipos >= 2); marcar("usuario", c.length > 0 && !contieneNombre); marcar("igual", c.length > 0 && c === k);
    };
    [idContra, idConfirma, idUsuario, idNombre].filter(Boolean).forEach((id) => $("#" + id, r).addEventListener("input", revisar));
  },

  formulario(r, idBoton, accion) {
    const boton = $("#" + idBoton, r), error = $("#authError", r);
    const enviar = async () => {
      error.textContent = ""; boton.disabled = true;
      const texto = boton.textContent; boton.textContent = "Verificando…";
      try { await accion(); }
      catch (e) { error.textContent = e.message || String(e); }
      finally { if (boton.isConnected) { boton.disabled = false; boton.textContent = texto; } }
    };
    boton.addEventListener("click", enviar);
    r.addEventListener("keydown", (e) => { if (e.key === "Enter" && !boton.disabled && e.target.tagName === "INPUT" && e.target.type !== "checkbox") { e.preventDefault(); enviar(); } });
  },

  pantallaCrearPrincipal() {
    this.pintar(`
      <h2>Configuración inicial</h2>
      <p class="auth-sub">Crea la <strong>cuenta principal</strong> (maestra de ceremonias). Será la única cuenta que nadie más podrá modificar. Después podrá dar de alta a otras personas.</p>
      ${this.campo("acNombre", "Nombre completo", { auto: "name", max: 120 })}
      ${this.campoSaludo("acSaludo")}
      ${this.campo("acUsuario", "Usuario (para iniciar sesión)", { auto: "username", max: 40 })}
      ${this.campo("acCorreo", "Correo institucional (correo maestro para enviar las invitaciones)", { tipo: "email", auto: "email", max: 150 })}
      ${this.campo("acContra", "Contraseña", { tipo: "password", auto: "new-password" })}
      ${this.campo("acConfirma", "Confirma la contraseña", { tipo: "password", auto: "new-password" })}
      ${this.reglas()}
      <button class="auth-boton" id="acCrear">Crear cuenta principal</button>
      <p class="auth-error" id="authError"></p>`, (r) => {
      this.ligarReglas(r, "acContra", "acConfirma", "acUsuario", "acNombre");
      this.formulario(r, "acCrear", async () => {
        const res = await ITT.api.authCrearPrincipal({
          nombreCompleto: $("#acNombre", r).value, nombreUsuario: $("#acUsuario", r).value, correo: $("#acCorreo", r).value,
          saludo: $("#acSaludo", r).value,
          contrasena: $("#acContra", r).value, confirmacion: $("#acConfirma", r).value,
        });
        this.pantallaClaveRecuperacion(res.claveRecuperacion, res.sesion, true);
      });
    });
  },

  pantallaClaveRecuperacion(clave, sesion, primeraVez) {
    this.pintar(`
      <h2>${primeraVez ? "Tu clave de recuperación" : "Nueva clave de recuperación"}</h2>
      <p class="auth-sub">Si algún día olvidas tu contraseña, esta clave te deja crear una nueva. <strong>Solo se muestra esta vez</strong> y sirve una sola vez.</p>
      <div class="auth-secreto">${esc(clave)}</div>
      <div class="auth-aviso">Escríbela en papel o imprímela y guárdala en un lugar seguro (no en esta computadora). Quien tenga esta clave puede entrar a la cuenta principal.</div>
      <label class="auth-check"><input type="checkbox" id="rcGuardada" /> Ya la guardé en un lugar seguro</label>
      <button class="auth-boton" id="rcContinuar" disabled>Continuar</button>`, (r) => {
      $("#rcGuardada", r).addEventListener("change", (e) => ($("#rcContinuar", r).disabled = !e.target.checked));
      $("#rcContinuar", r).addEventListener("click", () => this.aplicar(sesion));
    });
  },

  pantallaLogin(mensaje) {
    this.pintar(`
      <h2>Iniciar sesión</h2>
      <p class="auth-sub">${mensaje ? esc(mensaje) : "Escribe tu usuario y contraseña."}</p>
      ${this.campo("lgUsuario", "Usuario", { auto: "username", max: 40 })}
      ${this.campo("lgContra", "Contraseña", { tipo: "password", auto: "current-password" })}
      <button class="auth-boton" id="lgEntrar">Entrar</button>
      <p class="auth-error" id="authError"></p>
      <div class="auth-enlaces">
        <button class="auth-enlace" id="lgOlvide">¿Olvidaste tu contraseña?</button>
        <button class="auth-enlace" id="lgInvitacion">Tengo un código de invitación</button>
      </div>`, (r) => {
      this.formulario(r, "lgEntrar", async () => {
        const s = await ITT.api.authLogin({ usuario: $("#lgUsuario", r).value, contrasena: $("#lgContra", r).value });
        $("#lgContra", r).value = "";
        this.entrar(s);
      });
      $("#lgOlvide", r).addEventListener("click", () => this.pantallaRecuperar());
      $("#lgInvitacion", r).addEventListener("click", () => this.pantallaRegistro());
    });
  },

  entrar(sesion) {
    if (!this._resolver && this.sesion && this.sesion.id !== sesion.id) { location.reload(); return; }
    this.aplicar(sesion);
  },

  pantallaRecuperar() {
    this.pintar(`
      <h2>Recuperar acceso</h2>
      <p class="auth-sub"><strong>Cuenta principal:</strong> usa la clave de recuperación que guardaste al crear la cuenta.<br>
      <strong>Otras cuentas:</strong> pide a un administrador que te restablezca la contraseña desde Configuración → Usuarios.</p>
      ${this.campo("rcUsuario", "Usuario de la cuenta principal", { auto: "username", max: 40 })}
      ${this.campo("rcClave", "Clave de recuperación (XXXXX-XXXXX-XXXXX-XXXXX)", { max: 40 })}
      ${this.campo("rcNueva", "Contraseña nueva", { tipo: "password", auto: "new-password" })}
      ${this.campo("rcConfirma", "Confirma la contraseña nueva", { tipo: "password", auto: "new-password" })}
      ${this.reglas()}
      <button class="auth-boton" id="rcRecuperar">Cambiar contraseña y entrar</button>
      <p class="auth-error" id="authError"></p>
      <div class="auth-enlaces"><button class="auth-enlace" id="rcVolver">← Volver al inicio de sesión</button></div>`, (r) => {
      this.ligarReglas(r, "rcNueva", "rcConfirma", "rcUsuario", null);
      this.formulario(r, "rcRecuperar", async () => {
        const res = await ITT.api.authRecuperar({ usuario: $("#rcUsuario", r).value, clave: $("#rcClave", r).value, nueva: $("#rcNueva", r).value, confirmacion: $("#rcConfirma", r).value });
        this.pantallaClaveRecuperacion(res.claveRecuperacion, res.sesion, false);
      });
      $("#rcVolver", r).addEventListener("click", () => this.pantallaLogin());
    });
  },

  pantallaRegistro() {
    this.pintar(`
      <h2>Crear mi usuario</h2>
      <p class="auth-sub">Escribe el código de invitación que te dio un administrador. Es de un solo uso y vence.</p>
      ${this.campo("rgCodigo", "Código de invitación (XXXX-XXXX-XXXX)", { max: 20 })}
      ${this.campo("rgNombre", "Nombre completo", { auto: "name", max: 120 })}
      ${this.campoSaludo("rgSaludo")}
      ${this.campo("rgUsuario", "Usuario (para iniciar sesión)", { auto: "username", max: 40 })}
      ${this.campo("rgCorreo", "Correo institucional", { tipo: "email", auto: "email", max: 150 })}
      ${this.campo("rgContra", "Contraseña", { tipo: "password", auto: "new-password" })}
      ${this.campo("rgConfirma", "Confirma la contraseña", { tipo: "password", auto: "new-password" })}
      ${this.reglas()}
      <button class="auth-boton" id="rgCrear">Crear mi usuario y entrar</button>
      <p class="auth-error" id="authError"></p>
      <div class="auth-enlaces"><button class="auth-enlace" id="rgVolver">← Volver al inicio de sesión</button></div>`, (r) => {
      this.ligarReglas(r, "rgContra", "rgConfirma", "rgUsuario", "rgNombre");
      this.formulario(r, "rgCrear", async () => {
        const s = await ITT.api.authRegistro({
          codigo: $("#rgCodigo", r).value, nombreCompleto: $("#rgNombre", r).value, nombreUsuario: $("#rgUsuario", r).value, correo: $("#rgCorreo", r).value,
          saludo: $("#rgSaludo", r).value,
          contrasena: $("#rgContra", r).value, confirmacion: $("#rgConfirma", r).value,
        });
        this.entrar(s);
      });
      $("#rgVolver", r).addEventListener("click", () => this.pantallaLogin());
    });
  },

  pantallaCambioObligatorio() {
    const s = this.sesion || {};
    this.pintar(`
      <h2>Crea tu contraseña</h2>
      <p class="auth-sub">Hola, <strong>${esc(s.nombre || "")}</strong>. Entraste con una contraseña temporal; antes de continuar crea la tuya. Solo tú la conocerás.</p>
      ${this.campo("cbActual", "Contraseña temporal", { tipo: "password", auto: "current-password" })}
      ${this.campo("cbNueva", "Contraseña nueva", { tipo: "password", auto: "new-password" })}
      ${this.campo("cbConfirma", "Confirma la contraseña nueva", { tipo: "password", auto: "new-password" })}
      ${this.reglas()}
      <button class="auth-boton" id="cbGuardar">Guardar y entrar</button>
      <p class="auth-error" id="authError"></p>
      <div class="auth-enlaces"><button class="auth-enlace" id="cbSalir">Cerrar sesión</button></div>`, (r) => {
      this.ligarReglas(r, "cbNueva", "cbConfirma", null, null);
      this.formulario(r, "cbGuardar", async () => {
        const nueva = await ITT.api.authCambiarContrasena({ actual: $("#cbActual", r).value, nueva: $("#cbNueva", r).value, confirmacion: $("#cbConfirma", r).value });
        this.aplicar(nueva);
        if (!this._resolver) await refrescar();
      });
      $("#cbSalir", r).addEventListener("click", async () => { try { await ITT.api.authLogout(); } catch (_) {} location.reload(); });
    });
  },

  pantallaBloqueada() {
    const s = this.sesion || {};
    this.pintar(`
      <h2>Sesión bloqueada</h2>
      <p class="auth-sub">Por seguridad la sesión de <strong>${esc(s.nombre || "")}</strong> se bloqueó tras ${s.minutosInactividad || 30} minutos sin uso. Los celulares de escaneo siguen funcionando.</p>
      ${this.campo("bqContra", "Contraseña", { tipo: "password", auto: "current-password" })}
      <button class="auth-boton" id="bqDesbloquear">Desbloquear</button>
      <p class="auth-error" id="authError"></p>
      <div class="auth-enlaces"><button class="auth-enlace" id="bqOtro">Entrar con otro usuario</button></div>`, (r) => {
      this.formulario(r, "bqDesbloquear", async () => {
        try {
          const s2 = await ITT.api.authDesbloquear({ contrasena: $("#bqContra", r).value });
          this.aplicar(s2);
          if (!this._resolver) await refrescar();
        } catch (e) {
          if (e.codigo === "SIN_SESION") { location.reload(); return; }
          throw e;
        }
      });
      $("#bqOtro", r).addEventListener("click", async () => { try { await ITT.api.authLogout(); } catch (_) {} location.reload(); });
    });
  },

  pantallaError(mensaje) {
    this.pintar(`<h2>No se pudo iniciar</h2><p class="auth-sub">${esc(mensaje)}</p>
      <div class="auth-aviso">Revisa que PostgreSQL esté encendido y que se haya aplicado la migración del paso 9 (usuarios).</div>
      <button class="auth-boton" id="erReintentar">Reintentar</button>`, (r) => $("#erReintentar", r).addEventListener("click", () => location.reload()));
  },
};