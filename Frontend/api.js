(function () {
  const ITT = (window.ITT = window.ITT || {});

  const puente = window.chrome && window.chrome.webview ? window.chrome.webview : null;
  const USE_BACKEND = !!puente;
  const TIEMPO_MAXIMO_MS = 60000;

  const pendientes = new Map();
  let secuencia = 0;

  if (puente) {
    puente.addEventListener("message", (evento) => {
      const m = evento.data;
      if (!m || typeof m.id !== "number") return;
      const espera = pendientes.get(m.id);
      if (!espera) return;
      pendientes.delete(m.id);
      clearTimeout(espera.temporizador);
      if (m.ok) espera.resolve(m.datos);
      else {
        const error = new Error(m.mensaje || "Error del programa");
        error.codigo = m.codigo || null;
        if (["SIN_SESION", "SESION_BLOQUEADA", "CAMBIAR_CONTRASENA"].includes(error.codigo) && typeof ITT.api.alPerderSesion === "function")
          ITT.api.alPerderSesion(error.codigo);
        espera.reject(error);
      }
    });
  }

  function http(method, ruta, cuerpo) {
    return new Promise((resolve, reject) => {
      const id = ++secuencia;
      const temporizador = setTimeout(() => {
        pendientes.delete(id);
        reject(new Error("El programa no respondió a tiempo. Intenta de nuevo."));
      }, TIEMPO_MAXIMO_MS);
      pendientes.set(id, { resolve, reject, temporizador });
      puente.postMessage({ id, metodo: method, ruta, cuerpo: cuerpo === undefined ? null : cuerpo });
    });
  }
  const q = encodeURIComponent;

  const HttpBackend = {
    authEstado: () => http("GET", "/auth/estado"),
    authCrearPrincipal: (d) => http("POST", "/auth/principal", d),
    authLogin: (d) => http("POST", "/auth/login", d),
    authLogout: () => http("POST", "/auth/logout", {}),
    authDesbloquear: (d) => http("POST", "/auth/desbloquear", d),
    authCambiarContrasena: (d) => http("POST", "/auth/contrasena", d),
    authRecuperar: (d) => http("POST", "/auth/recuperar", d),
    authNuevaClaveRecuperacion: (d) => http("POST", "/auth/recuperacion/nueva", d),
    authRegistro: (d) => http("POST", "/auth/registro", d),
    authActividad: () => http("POST", "/auth/actividad", {}),
    authCambiarMiCorreo: (d) => http("PUT", "/auth/correo", d),
    authCambiarMiSaludo: (d) => http("PUT", "/auth/saludo", d),
    getCorreoConfig: () => http("GET", "/correo/config"),
    guardarCorreoConfig: (d) => http("PUT", "/correo/config", d),
    conectarMicrosoft: () => http("POST", "/correo/microsoft/conectar", {}),
    estadoMicrosoft: () => http("GET", "/correo/microsoft/estado"),
    desconectarCorreo: () => http("POST", "/correo/desconectar", {}),
    probarCorreo: (d) => http("POST", "/correo/prueba", d),
    getProgresoCorreo: () => http("GET", "/correo/progreso"),
    detenerCorreos: () => http("POST", "/correo/detener", {}),
    getCorreosEvento: (ev) => http("GET", `/eventos/${q(ev)}/correos`),
    enviarCorreos: (ev, d) => http("POST", `/eventos/${q(ev)}/correos/enviar`, d),
    vistaPreviaCorreo: (id) => http("GET", `/graduados/${q(id)}/correo/vista`),
    cambiarCorreoGraduado: (id, correo) => http("PUT", `/graduados/${q(id)}/correo`, { correo }),
    getUsuarios: () => http("GET", "/usuarios"),
    crearUsuario: (d) => http("POST", "/usuarios", d),
    actualizarUsuario: (id, d) => http("PUT", `/usuarios/${q(id)}`, d),
    restablecerContrasena: (id) => http("POST", `/usuarios/${q(id)}/restablecer`, {}),
    getInvitaciones: () => http("GET", "/usuarios/invitaciones"),
    crearInvitacion: (d) => http("POST", "/usuarios/invitaciones", d),
    revocarInvitacion: (id) => http("DELETE", `/usuarios/invitaciones/${q(id)}`),
    getBitacora: (limite) => http("GET", `/usuarios/bitacora?limite=${limite || 200}`),
    getCarreras: () => http("GET", "/carreras"),
    getCarrerasDetalle: () => http("GET", "/carreras/detalle"),
    getDepartamentos: () => http("GET", "/departamentos"),
    crearCarrera: (d) => http("POST", "/carreras", d),
    actualizarCarrera: (nombre, d) => http("PUT", `/carreras/${q(nombre)}`, d),
    getEventos: () => http("GET", "/eventos"),
    crearEvento: (d) => http("POST", "/eventos", d),
    eliminarEvento: (id) => http("DELETE", `/eventos/${q(id)}`),
    editarEvento: (id, d) => http("PUT", `/eventos/${q(id)}`, d),
    proponerCeremonias: (d) => http("POST", "/eventos/propuesta", d),
    aplicarPropuesta: (d) => http("POST", "/eventos/propuesta/aplicar", d),
    getGraduados: (ev) => http("GET", `/eventos/${q(ev)}/graduados`),
    crearGraduado: (ev, d) => http("POST", `/eventos/${q(ev)}/graduados`, d),
    eliminarGraduado: (id) => http("DELETE", `/graduados/${id}`),
    importarGraduados: ({ eventoId, alumnos, hojaTotal }) => http("POST", `/eventos/${q(eventoId)}/graduados/importar`, { alumnos, hojaTotal }),
    getReservados: (ev) => http("GET", `/eventos/${q(ev)}/reservados`),
    getButacasMalEstado: () => http("GET", "/butacas/mal-estado"),
    marcarButacaMalEstado: (asiento, motivo) => http("PUT", `/butacas/mal-estado/${q(asiento)}`, { motivo }),
    quitarButacaMalEstado: (asiento) => http("DELETE", `/butacas/mal-estado/${q(asiento)}`),
    asignarReservado: (ev, asiento, nombre) => http("PUT", `/eventos/${q(ev)}/reservados/${q(asiento)}`, { nombre }),
    generarQR: (ev, carrera) => http("POST", `/eventos/${q(ev)}/qr/generar`, { carrera: carrera || null }),
    getResumenQR: (ev) => http("GET", `/eventos/${q(ev)}/qr/resumen`),
    getCodigosQR: (ev, carrera) => http("GET", `/eventos/${q(ev)}/qr${carrera ? "?carrera=" + q(carrera) : ""}`),
    validarAcceso: (ev, token, estacion) => http("POST", `/eventos/${q(ev)}/acceso/validar`, { token, estacion }),
    getAccesos: (ev, limite) => http("GET", `/eventos/${q(ev)}/accesos?limite=${limite || 200}`),
    getEstadisticasEvento: (ev) => http("GET", `/eventos/${q(ev)}/estadisticas`),
    getEstadisticasGlobales: () => http("GET", "/estadisticas/globales"),
    abrirEntradaGeneral: (ev) => http("POST", `/eventos/${q(ev)}/acceso/abrir`, {}),
    cerrarEntradaGeneral: (ev) => http("DELETE", `/eventos/${q(ev)}/acceso/abrir`),
    // Escaneo con celulares (servidor en la red local)
    getMovil: () => http("GET", "/movil"),
    iniciarMovil: (eventoId) => http("POST", "/movil/iniciar", { eventoId }),
    detenerMovil: () => http("POST", "/movil/detener", {}),
    desconectarMovil: (id) => http("DELETE", `/movil/dispositivos/${q(id)}`),
    renovarEstacionMovil: (tipo) => http("POST", `/movil/estaciones/${q(tipo)}/renovar`, {}),
  };

  ITT.api = USE_BACKEND ? HttpBackend : ITT.mock;
  ITT.api.modo = USE_BACKEND ? "backend" : "simulado";

  if (!USE_BACKEND) {
    const soloEscritorio = async () => { throw new Error("Esta función solo está disponible dentro de la aplicación de escritorio."); };
    if (!ITT.api.getCarrerasDetalle) ITT.api.getCarrerasDetalle = async () => (await ITT.api.getCarreras()).map((nombre) => ({ nombre, virtual: false, departamento: "" }));
    if (!ITT.api.getDepartamentos) ITT.api.getDepartamentos = async () => [];
    if (!ITT.api.getMovil) ITT.api.getMovil = async () => ({ activo: false, soloEscritorio: true });
    const sesionDemo = { id: 0, usuario: "demo", nombre: "Modo simulado", rol: "PRINCIPAL", esAdministrador: true, debeCambiarContrasena: false, bloqueada: false, minutosInactividad: 30 };
    if (!ITT.api.authEstado) ITT.api.authEstado = async () => ({ configurado: true, sesion: sesionDemo });
    if (!ITT.api.authActividad) ITT.api.authActividad = async () => sesionDemo;
    if (!ITT.api.authLogout) ITT.api.authLogout = async () => ({ ok: true });
    ["authCrearPrincipal", "authLogin", "authDesbloquear", "authCambiarContrasena", "authRecuperar", "authNuevaClaveRecuperacion", "authRegistro",
     "getUsuarios", "crearUsuario", "actualizarUsuario", "restablecerContrasena", "getInvitaciones", "crearInvitacion", "revocarInvitacion", "getBitacora",
     "authCambiarMiCorreo", "authCambiarMiSaludo", "getCorreoConfig", "guardarCorreoConfig", "conectarMicrosoft", "estadoMicrosoft", "desconectarCorreo", "probarCorreo",
     "getCorreosEvento", "enviarCorreos", "vistaPreviaCorreo", "cambiarCorreoGraduado", "detenerCorreos"].forEach((f) => {
      if (!ITT.api[f]) ITT.api[f] = soloEscritorio;
    });
    if (!ITT.api.getProgresoCorreo) ITT.api.getProgresoCorreo = async () => ({ enCurso: false });
    if (!ITT.api.getButacasMalEstado) ITT.api.getButacasMalEstado = async () => [];
    ["marcarButacaMalEstado", "quitarButacaMalEstado"].forEach((f) => { if (!ITT.api[f]) ITT.api[f] = soloEscritorio; });
    ["crearCarrera", "actualizarCarrera", "editarEvento", "proponerCeremonias", "aplicarPropuesta",
     "abrirEntradaGeneral", "cerrarEntradaGeneral", "iniciarMovil", "detenerMovil", "desconectarMovil", "renovarEstacionMovil"].forEach((f) => {
      if (!ITT.api[f]) ITT.api[f] = soloEscritorio;
    });
  }
})();