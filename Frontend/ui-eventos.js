const fechaCorta = (iso) => { const [y, m, d] = String(iso).split("-"); return `${d}/${m}/${y}`; };

const MAX_GRADUADOS_CEREMONIA = 160;
const MAX_CEREMONIAS_ORDINARIAS = 6;   
const MAX_CEREMONIAS_SEMESTRE = 7;

async function cargarCarreras() {
  let detalle = null;
  try { detalle = await ITT.api.getCarrerasDetalle(); } catch (_) { detalle = null; }
  if (detalle && detalle.length) {
    ITT.core.registrarCarreras(detalle.map((c) => c.nombre), detalle.filter((c) => c.virtual).map((c) => c.nombre));
  } else {
    ITT.core.registrarCarreras(await ITT.api.getCarreras(), []);
  }
  App.carreras = ITT.core.CARRERAS;
}

const etiquetaVirtual = (c) => (ITT.core.esVirtual(c) && !/virtual/i.test(c) ? " · virtual" : "");

function ceremoniasDelSemestre(fechaISO, excluirId) {
  if (!fechaISO) return [];
  const s = ITT.core.semestreDe(fechaISO);
  return App.eventos.filter((e) => e.id !== excluirId && ITT.core.semestreDe(e.fecha) === s);
}
function estadoSemestre(fechaISO, excluirId) {
  const del = ceremoniasDelSemestre(fechaISO, excluirId);
  const ordinarias = del.filter((e) => !e.emergencia).length;
  return { total: del.length, ordinarias, lleno: del.length >= MAX_CEREMONIAS_SEMESTRE, emergencia: ordinarias >= MAX_CEREMONIAS_ORDINARIAS && del.length < MAX_CEREMONIAS_SEMESTRE };
}

Views.eventos = {
  render() {
    const t = $("#tablaEventos");
    if (!App.eventos.length) { t.innerHTML = `<tr><td colspan="9" class="empty-state">Aún no hay ceremonias. Crea la primera con “+ Nuevo evento” o usa “Sugerir ceremonias”.</td></tr>`; return; }
    t.innerHTML = App.eventos.map((e) => `
      <tr class="${e.id === App.eventoId ? "actual" : ""}" data-id="${esc(e.id)}" style="cursor:pointer;">
        <td class="col-evento"><strong>${esc(e.nombre)}</strong>${e.id === App.eventoId ? ` <span class="badge si">Actual</span>` : ""}${e.emergencia ? ` <span class="badge no" title="Séptima ceremonia del semestre">Emergencia</span>` : ""}</td>
        <td class="nw">${fechaCorta(e.fecha)}</td><td class="nw">${ITT.core.horaLegible(e.hora)}</td>
        <td>${e.carreras.map((c, i) => `<span class="tag">${i + 1}. ${esc(c)}${etiquetaVirtual(c)}</span>`).join("")}</td>
        <td class="num">${fmt(e.totalGraduados)}<span style="color:var(--muted);font-size:11px;"> / ${MAX_GRADUADOS_CEREMONIA}</span></td><td class="num">${fmt(e.totalInvitados)}</td>
        <td class="num"><strong>${fmt(e.butacasOcupadas)}</strong></td><td class="num">${fmt(e.butacasLibres)}</td>
        <td class="nw"><button class="btn-ghost" data-edit="${esc(e.id)}">Editar</button> <button class="btn-ghost" data-del="${esc(e.id)}">Eliminar</button></td>
      </tr>`).join("");
  },
};


function htmlFormularioCarrera() {
  return `
    <div class="form-grid">
      <label class="field full">Nombre de la carrera<input class="nc-nombre" placeholder="Ej. Ing. en Energías Renovables" maxlength="120" /></label>
      <label class="field">Departamento (opcional)<select class="nc-depto"><option value="">Por asignar</option></select></label>
      <label class="field" style="justify-content:flex-end;"><span><input type="checkbox" class="nc-virtual" /> Carrera virtual</span></label>
    </div>
    <p class="hint" style="margin:4px 0 0;">Virtual es solo una etiqueta: sus egresados asisten a la ceremonia, ocupan asiento y cuentan para el máximo de ${MAX_GRADUADOS_CEREMONIA}.</p>`;
}

async function llenarDepartamentos(raiz) {
  const sel = $(".nc-depto", raiz);
  if (!sel) return;
  try {
    const deptos = await ITT.api.getDepartamentos();
    sel.innerHTML = `<option value="">Por asignar</option>` +
      deptos.filter((d) => d !== "POR ASIGNAR").map((d) => `<option value="${esc(d)}">${esc(d)}</option>`).join("");
  } catch (_) { /* se queda en “Por asignar” */ }
}

async function crearCarreraDesdeFormulario(raiz) {
  const nombre = $(".nc-nombre", raiz).value.trim();
  if (nombre.length < 3) throw new Error("Escribe el nombre de la carrera (mínimo 3 letras).");
  const nueva = await ITT.api.crearCarrera({
    nombre,
    virtual: $(".nc-virtual", raiz).checked,
    departamento: $(".nc-depto", raiz).value || null,
  });
  await cargarCarreras();
  return nueva.nombre;
}

function abrirModalCatalogo() {
  const pintarLista = async (raiz) => {
    const cont = $("#catLista", raiz);
    let detalle = [];
    try { detalle = await ITT.api.getCarrerasDetalle(); }
    catch (e) { cont.innerHTML = `<p class="hint">${esc(e.message)}</p>`; return; }
    cont.innerHTML = `<table class="data-table compacta"><thead><tr><th>Carrera</th><th>Departamento</th><th>Virtual</th></tr></thead><tbody>` +
      detalle.map((c) => `<tr><td>${esc(c.nombre)}</td><td>${esc(c.departamento)}</td>
        <td><input type="checkbox" data-virtual="${esc(c.nombre)}" ${c.virtual ? "checked" : ""} /></td></tr>`).join("") + `</tbody></table>`;
  };

  Modal.abrir({
    titulo: "Carreras del catálogo", ancho: true,
    cuerpo: `
      <div id="catNueva">${htmlFormularioCarrera()}
        <div style="margin:10px 0 18px;"><button type="button" id="catCrear" class="btn-primary btn-sm">+ Agregar carrera</button></div>
      </div>
      <strong style="font-size:13px;">Carreras registradas</strong>
      <p class="hint" style="margin:2px 0 8px;">Marca “Virtual” para etiquetar una carrera; el cambio se guarda al momento.</p>
      <div id="catLista" style="max-height:280px;overflow:auto;"></div>`,
    alMontar: (ctx) => {
      llenarDepartamentos($("#catNueva", ctx.el));
      pintarLista(ctx.el);
      $("#catCrear", ctx.el).addEventListener("click", async () => {
        try {
          const nombre = await crearCarreraDesdeFormulario($("#catNueva", ctx.el));
          $(".nc-nombre", ctx.el).value = ""; $(".nc-virtual", ctx.el).checked = false;
          Toast.show(`Carrera “${nombre}” agregada.`, "ok");
          await pintarLista(ctx.el);
        } catch (e) { Toast.show(e.message || String(e), "error", { ms: 7000 }); }
      });
      ctx.el.addEventListener("change", async (e) => {
        const nombre = e.target.dataset && e.target.dataset.virtual;
        if (nombre === undefined) return;
        try {
          await ITT.api.actualizarCarrera(nombre, { virtual: e.target.checked });
          await cargarCarreras(); await refrescar();
          Toast.show(`“${nombre}” ${e.target.checked ? "ahora es virtual" : "ya no es virtual"}.`, "ok", { ms: 2200 });
        } catch (err) { e.target.checked = !e.target.checked; Toast.show(err.message || String(err), "error", { ms: 6000 }); }
      });
    },
    botones: [{ texto: "Cerrar", clase: "btn-primary" }],
  });
}

function abrirModalEvento(evento = null) {
  const editando = !!evento;
  const elegidas = editando ? evento.carreras.slice() : [];
  const MAX = ITT.core.MAX_CARRERAS_POR_EVENTO;
  const cuerpo = `
    <div class="form-grid">
      <label class="field full">Nombre del evento (opcional)<input id="evNombre" placeholder="Si lo dejas vacío se genera con la fecha y la hora" value="${editando ? esc(evento.nombre) : ""}" /></label>
      <label class="field">Fecha<input type="date" id="evFecha" value="${editando ? esc(evento.fecha) : ""}" /></label>
      <label class="field">Hora<input type="time" id="evHora" value="${editando ? esc(evento.hora) : "11:00"}" /></label>
    </div>
    <div id="evAviso"></div>
    <div style="margin-top:16px;display:flex;justify-content:space-between;align-items:center;">
      <strong style="font-size:13px;">Carreras <span id="evContador" style="color:var(--muted);font-weight:400;"></span></strong>
      <span><button type="button" id="evNuevaCarrera" class="btn-ghost btn-sm">¿No está? Crear carrera</button>
      <button type="button" id="evAdd" class="btn-secondary btn-sm">+ Agregar carrera</button></span>
    </div>
    <p class="hint" style="margin:4px 0 10px;">Máximo ${MAX}. El orden en que las agregues es el orden en que se sientan los alumnos en el teatro. Una carrera solo puede estar en una ceremonia por semestre.</p>
    <div id="evCrearCarrera" hidden style="border:1px solid var(--border,#e2e8f0);border-radius:8px;padding:12px;margin-bottom:12px;">
      ${htmlFormularioCarrera()}
      <div style="margin-top:10px;"><button type="button" id="evCrearCarreraOk" class="btn-primary btn-sm">Crear y agregar a este evento</button></div>
    </div>
    <div id="evCarreras"></div>`;

  Modal.abrir({
    titulo: editando ? "Editar evento" : "Nuevo evento", cuerpo, ancho: true,
    alMontar: (ctx) => {
      const pintar = () => {
        $("#evCarreras", ctx.el).innerHTML = elegidas.map((c, i) => `
          <div class="carrera-fila"><span class="orden">${i + 1}.</span>
            <select data-i="${i}"><option value="">— Selecciona una carrera —</option>
              ${App.carreras.map((x) => { const usada = elegidas.includes(x) && x !== c; return `<option value="${esc(x)}" ${x === c ? "selected" : ""} ${usada ? "disabled" : ""}>${esc(x)}${etiquetaVirtual(x)}${usada ? " (ya agregada)" : ""}</option>`; }).join("")}
            </select><button type="button" class="btn-ghost" data-rm="${i}" title="Quitar">✕</button></div>`).join("");
        $("#evContador", ctx.el).textContent = `(${elegidas.filter(Boolean).length}/${MAX})`;
        $("#evAdd", ctx.el).disabled = elegidas.length >= MAX;
      };

      const avisar = () => {
        const fecha = $("#evFecha", ctx.el).value;
        const caja = $("#evAviso", ctx.el);
        if (!fecha) { caja.innerHTML = ""; return; }
        const excluir = editando ? evento.id : null;
        const s = estadoSemestre(fecha, excluir);
        const semestre = ITT.core.semestreDe(fecha);
        const cambiaSemestre = editando && semestre !== ITT.core.semestreDe(evento.fecha);
        if (s.lleno || (cambiaSemestre && s.ordinarias >= MAX_CEREMONIAS_ORDINARIAS)) {
          caja.innerHTML = `<div class="aviso"><strong>Semestre ${esc(semestre)} lleno:</strong> ya tiene ${s.total} ceremonias (máximo ${MAX_CEREMONIAS_SEMESTRE}: ${MAX_CEREMONIAS_ORDINARIAS} ordinarias + 1 de emergencia). Elige otra fecha.</div>`;
        } else if (!editando && s.emergencia) {
          caja.innerHTML = `<div class="aviso"><strong>Ceremonia de EMERGENCIA:</strong> el semestre ${esc(semestre)} ya tiene sus ${MAX_CEREMONIAS_ORDINARIAS} ceremonias ordinarias; esta sería la 7.ª.
            <label style="display:block;margin-top:6px;"><input type="checkbox" id="evConfEmergencia" /> Confirmo que quiero crearla como ceremonia de emergencia</label></div>`;
        } else {
          caja.innerHTML = `<p class="hint" style="margin:6px 0 0;">Semestre ${esc(semestre)}: ${s.ordinarias} de ${MAX_CEREMONIAS_ORDINARIAS} ceremonias ordinarias${s.total > s.ordinarias ? " + emergencia" : ""}${editando ? " (sin contar esta)" : ""}.</p>`;
        }
        const hora = $("#evHora", ctx.el).value;
        const turno = (h) => (h && Number(h.split(":")[0]) >= 14 ? "tarde" : "mañana");
        const mismoDia = App.eventos.filter((e) => e.fecha === fecha && e.id !== excluir);
        if (mismoDia.length >= 2) {
          caja.innerHTML += `<div class="aviso"><strong>Ese día ya tiene 2 ceremonias</strong> (${mismoDia.map((e) => esc(e.nombre)).join(" y ")}). Máximo 2 por día: una en la mañana y otra en la tarde. Elige otro día.</div>`;
        } else if (mismoDia.length === 1) {
          const otra = mismoDia[0], ocupado = turno(otra.hora);
          caja.innerHTML += hora && turno(hora) === ocupado
            ? `<div class="aviso">Ese día ya hay ceremonia en la <strong>${ocupado}</strong> (${esc(otra.nombre)}). Pon esta en la ${ocupado === "mañana" ? "tarde (desde las 14:00)" : "mañana (antes de las 14:00)"}.</div>`
            : `<p class="hint" style="margin:4px 0 0;">Ese día también hay ceremonia en la ${ocupado} (${esc(otra.nombre)}).</p>`;
        }
      };

      $("#evAdd", ctx.el).addEventListener("click", () => { if (elegidas.length < MAX) { elegidas.push(""); pintar(); } });
      ctx.el.addEventListener("change", (e) => { if (e.target.dataset && e.target.dataset.i !== undefined) { elegidas[+e.target.dataset.i] = e.target.value; pintar(); } });
      ctx.el.addEventListener("click", (e) => { const rm = e.target.dataset && e.target.dataset.rm; if (rm !== undefined && rm !== "") { elegidas.splice(+rm, 1); pintar(); } });
      $("#evFecha", ctx.el).addEventListener("change", avisar);
      $("#evHora", ctx.el).addEventListener("change", avisar);

      // Crear una carrera nueva sin salir del evento
      const zona = $("#evCrearCarrera", ctx.el);
      $("#evNuevaCarrera", ctx.el).addEventListener("click", () => { zona.hidden = !zona.hidden; if (!zona.hidden) llenarDepartamentos(zona); });
      $("#evCrearCarreraOk", ctx.el).addEventListener("click", async () => {
        try {
          const nombre = await crearCarreraDesdeFormulario(zona);
          $(".nc-nombre", zona).value = ""; $(".nc-virtual", zona).checked = false; zona.hidden = true;
          const hueco = elegidas.indexOf("");
          if (hueco >= 0) elegidas[hueco] = nombre; else if (elegidas.length < MAX) elegidas.push(nombre);
          pintar();
          Toast.show(`Carrera “${nombre}” creada y agregada.`, "ok");
        } catch (e) { Toast.show(e.message || String(e), "error", { ms: 7000 }); }
      });

      if (!editando) elegidas.push("");
      pintar(); avisar();
    },
    botones: [
      { texto: "Cancelar" },
      { texto: editando ? "Guardar cambios" : "Guardar evento", clase: "btn-primary", onClick: async (ctx) => {
        const fecha = $("#evFecha", ctx.el).value, hora = $("#evHora", ctx.el).value;
        const carreras = elegidas.filter(Boolean);
        const nombre = $("#evNombre", ctx.el).value;
        if (!fecha || !hora) throw new Error("Indica la fecha y la hora.");
        if (!carreras.length) throw new Error("Agrega al menos una carrera.");

        if (editando) {
          const cambios = { fecha, hora, carreras };
          if (nombre.trim() !== evento.nombre) cambios.nombre = nombre;   
          let editado;
          try {
            editado = await ITT.api.editarEvento(evento.id, cambios);
          } catch (e) {
            if (e.codigo !== "CARRERA_CON_ALUMNOS") throw e;
            const ok = await confirmar(e.message + " Esta acción no se puede deshacer.", {
              titulo: "Quitar carrera con egresados", textoOk: "Quitar y eliminar egresados", peligro: true });
            if (!ok) return false;  
            editado = await ITT.api.editarEvento(evento.id, { ...cambios, quitarAlumnos: true });
          }
          await refrescar();
          Toast.show(`Evento “${editado.nombre}” actualizado.`, "ok");
          return;
        }

        const s = estadoSemestre(fecha, null);
        if (s.lleno) throw new Error(`El semestre ${ITT.core.semestreDe(fecha)} ya tiene ${MAX_CEREMONIAS_SEMESTRE} ceremonias. Elige otra fecha.`);
        let emergencia = false;
        if (s.emergencia) {
          const casilla = $("#evConfEmergencia", ctx.el);
          if (!casilla || !casilla.checked) throw new Error("Esta sería la 7.ª ceremonia del semestre (emergencia). Marca la casilla para confirmarla.");
          emergencia = true;
        }
        const nuevo = await ITT.api.crearEvento({ nombre, fecha, hora, carreras, emergencia });
        App.eventoId = nuevo.id;
        await refrescar();
        Toast.show(`Evento “${nuevo.nombre}” creado con ${carreras.length} carrera(s)${emergencia ? " (emergencia)" : ""}.`, "ok");
      } },
    ],
  });
}

function abrirModalSugerir() {
  const hoy = new Date();
  const anioHoy = hoy.getFullYear(), periodoHoy = hoy.getMonth() < 6 ? 1 : 2;
  const estado = { propuesta: null, horaManana: "10:00", horaTarde: "17:00" };

  Modal.abrir({
    titulo: "Sugerir ceremonias", ancho: true,
    cuerpo: `
      <p class="hint" style="margin:0 0 10px;">Indica cuántos egresados tiene cada carrera (o carga el Excel y se cuentan solos). El sistema propone cuántas ceremonias hacen falta y cómo repartir las carreras: máximo <strong>${MAX_GRADUADOS_CEREMONIA}</strong> egresados por ceremonia, una carrera nunca se parte, las carreras del <strong>mismo departamento</strong> se mantienen juntas siempre que no haga falta otra ceremonia, y hasta ${MAX_CEREMONIAS_ORDINARIAS} ceremonias ordinarias + 1 de emergencia por semestre. Hay <strong>2 ceremonias por día</strong> (mañana y tarde): si un departamento se tiene que partir, se procura que quede el mismo día. Tú confirmas antes de crear nada.</p>
      <div class="form-grid">
        <label class="field">Año<input type="number" id="pxAnio" min="2000" max="2100" step="1" value="${anioHoy}" /></label>
        <label class="field">Semestre<select id="pxPeriodo"><option value="1" ${periodoHoy === 1 ? "selected" : ""}>1 (enero – junio)</option><option value="2" ${periodoHoy === 2 ? "selected" : ""}>2 (julio – diciembre)</option></select></label>
        <label class="field">Lugares de reserva por ceremonia<input type="number" id="pxReserva" min="0" max="40" step="1" value="0" title="Lugares que se dejan libres en cada ceremonia para alumnos que se agreguen tarde" /></label>
        <p class="hint" style="margin:0;align-self:end;">0 = se llena hasta ${MAX_GRADUADOS_CEREMONIA}. Con 10, cada ceremonia se planea para ${MAX_GRADUADOS_CEREMONIA - 10} y quedan 10 libres para altas tardías.</p>
        <label class="field full">Contar desde Excel (opcional)<input type="file" id="pxArchivo" accept=".xlsx,.xls" /></label>
      </div>
      <div id="pxExcelInfo"></div>
      <div id="pxConteos" style="max-height:230px;overflow:auto;margin-top:10px;"></div>
      <div style="margin:10px 0;display:flex;gap:10px;align-items:center;">
        <button type="button" id="pxCalcular" class="btn-secondary">Calcular propuesta</button>
        <span id="pxTotal" class="hint" style="margin:0;"></span>
      </div>
      <div id="pxResultado" style="max-height:55vh;overflow:auto;"></div>`,
    alMontar: (ctx) => {
      const filas = () => $$("input[data-c]", ctx.el);
      const pintarConteos = (valores = {}) => {
        $("#pxConteos", ctx.el).innerHTML = `<table class="data-table compacta"><thead><tr><th>Carrera</th><th class="num">Egresados</th></tr></thead><tbody>` +
          App.carreras.map((c) => `<tr><td>${esc(c)}${etiquetaVirtual(c)}</td>
            <td class="num"><input type="number" min="0" data-c="${esc(c)}" value="${valores[c] ? valores[c] : ""}" style="width:80px;text-align:right;" /></td></tr>`).join("") + `</tbody></table>`;
        actualizarTotal();
      };
      const leerConteos = () => filas().map((i) => ({ carrera: i.dataset.c, graduados: Number(i.value) || 0 })).filter((c) => c.graduados > 0);
      const actualizarTotal = () => { const t = leerConteos().reduce((s, c) => s + c.graduados, 0); $("#pxTotal", ctx.el).textContent = t ? `Total: ${t} egresados` : ""; };
      const invalidar = () => { estado.propuesta = null; $("#pxResultado", ctx.el).innerHTML = ""; actualizarTotal(); };

      pintarConteos();
      ctx.el.addEventListener("input", (e) => { if (e.target.dataset && e.target.dataset.c !== undefined) invalidar(); });
      const semestreElegido = () => {
        const anio = Math.trunc(Number($("#pxAnio", ctx.el).value));
        if (!(anio >= 2000 && anio <= 2100)) throw new Error("Escribe un año válido (entre 2000 y 2100).");
        return `${anio}-${$("#pxPeriodo", ctx.el).value}`;
      };
      $("#pxAnio", ctx.el).addEventListener("input", invalidar);
      $("#pxPeriodo", ctx.el).addEventListener("change", invalidar);
      $("#pxReserva", ctx.el).addEventListener("input", invalidar);
      const reservaElegida = () => {
        const r = Number($("#pxReserva", ctx.el).value || 0);
        if (!Number.isInteger(r) || r < 0 || r > 40) throw new Error("Los lugares de reserva deben ser un número entero de 0 a 40.");
        return r;
      };

      $("#pxArchivo", ctx.el).addEventListener("change", async (e) => {
        const f = e.target.files[0]; if (!f) return;
        try {
          const datos = ITT.excel.leerExcel(XLSX, await f.arrayBuffer());
          const conteo = {}, raras = {};
          datos.alumnos.forEach((a) => {
            const c = ITT.core.carreraCanonica(a.carrera);
            if (c) conteo[c] = (conteo[c] || 0) + 1; else raras[a.carrera] = (raras[a.carrera] || 0) + 1;
          });
          pintarConteos(conteo); invalidar();
          const listaRaras = Object.entries(raras);
          $("#pxExcelInfo", ctx.el).innerHTML = `<p class="hint" style="margin:6px 0 0;">${esc(f.name)}: ${fmt(datos.alumnos.length)} alumnos leídos.</p>` +
            (listaRaras.length ? `<div class="aviso"><strong>Carreras que no están en el catálogo:</strong> ${listaRaras.map(([c, n]) => `${esc(c)}: ${n}`).join(" · ")}. Agrégalas con el botón “Carreras” y vuelve a cargar el archivo.</div>` : "");
        } catch (err) {
          $("#pxExcelInfo", ctx.el).innerHTML = `<div class="aviso">${esc(err.message || "No pude leer el archivo.")}</div>`;
        }
        e.target.value = "";
      });

      $("#pxCalcular", ctx.el).addEventListener("click", async () => {
        const carreras = leerConteos();
        if (!carreras.length) return Toast.show("Escribe cuántos egresados tiene al menos una carrera.", "error");
        const boton = $("#pxCalcular", ctx.el); boton.disabled = true;
        try {
          const semestre = semestreElegido();
          const p = await ITT.api.proponerCeremonias({ semestre, lugaresReserva: reservaElegida(), carreras });
          estado.propuesta = p; estado.semestre = semestre;
          pintarPropuesta(p, semestre);
        } catch (e) { Toast.show(e.message || String(e), "error", { ms: 7000 }); }
        finally { boton.disabled = false; }
      });

      const pintarPropuesta = (p, semestre) => {
        const avisos = (p.advertencias || []).map((a) => `<div class="aviso">${esc(a)}</div>`).join("");
        const cap = p.capacidadPorCeremonia || MAX_GRADUADOS_CEREMONIA;
        const partidos = p.departamentosPartidos || [];
        const deptos = !p.grupos.length ? "" : partidos.length
          ? `<div class="hint" style="margin:6px 0;"><strong>Departamentos en más de una ceremonia:</strong><br>${partidos.map((d) =>
              `${esc(d.departamento)} (${d.graduados} egresados) → ceremonias ${d.ceremonias.join(" y ")}${d.mismoDia ? " (el mismo día: mañana y tarde)" : ""}: ${esc(d.motivo)}.`).join("<br>")}</div>`
          : `<div class="hint" style="margin:6px 0;">✓ Cada departamento quedó completo en una sola ceremonia.</div>`;
        const porDepto = (g) => {
          const bloques = [];
          g.carreras.forEach((c) => {
            const d = c.departamento || "Sin departamento";
            const ult = bloques[bloques.length - 1];
            if (ult && ult.d === d) ult.c.push(c); else bloques.push({ d, c: [c] });
          });
          return bloques.map((b) => `<div style="margin:4px 0;"><span class="hint" style="margin:0 6px 0 0;">${esc(b.d)}:</span>${b.c.map((c) =>
            `<span class="tag">${esc(c.carrera)}${etiquetaVirtual(c.carrera)} (${c.graduados})</span>`).join("")}</div>`).join("");
        };
        const tarjetaCeremonia = (g, i) => `
          <div class="pxCer" data-g="${i}" style="border-left:4px solid ${g.turno === "Mañana" ? "#e0b23c" : "#5b6fb3"};padding:8px 0 8px 12px;margin:8px 0;">
            <div style="display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap;">
              <strong>${g.turno === "Mañana" ? "☀ Mañana" : "🌙 Tarde"} · Ceremonia ${g.numero}${g.emergencia ? ` <span class="badge no">Emergencia</span>` : ""}</strong>
              <span class="hint" style="margin:0;"><strong>${g.totalGraduados}</strong> / ${cap} egresados${p.lugaresReserva ? ` (+${p.lugaresReserva} de reserva)` : ""} · ~${g.pasesEstimados.toFixed(2)} invitados por alumno</span>
            </div>
            <div style="margin:6px 0 6px;">${porDepto(g)}</div>
            <label class="field" style="max-width:180px;">Hora<input type="time" class="pxHora" data-turno="${esc(g.turno)}" value="${g.turno === "Mañana" ? estado.horaManana : estado.horaTarde}" /></label>
          </div>`;
        const dias = [];
        p.grupos.forEach((g, i) => { (dias[g.dia - 1] = dias[g.dia - 1] || []).push({ g, i }); });
        const grupos = `
          <div class="form-grid" style="margin:8px 0;">
            <label class="field">Primer día<input type="date" id="pxPrimerDia" /></label>
            <label class="field">Hora de la mañana<input type="time" id="pxHoraManana" value="${estado.horaManana}" /></label>
            <label class="field">Hora de la tarde<input type="time" id="pxHoraTarde" value="${estado.horaTarde}" /></label>
            <p class="hint" style="margin:0;align-self:end;">Al elegir el primer día se llenan los demás en días hábiles seguidos (puedes cambiar cada uno). Mañana = antes de las ${p.horaInicioTarde || 14}:00.</p>
          </div>` + dias.map((lista, d) => `
          <div class="panel pxDia" data-dia="${d + 1}" style="margin:8px 0;padding:12px;">
            <div style="display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap;">
              <strong style="font-size:15px;">Día ${d + 1}</strong>
              <label class="field" style="max-width:200px;margin:0;">Fecha<input type="date" class="pxFecha" /></label>
            </div>
            ${lista.map(({ g, i }) => tarjetaCeremonia(g, i)).join("")}
          </div>`).join("");
        const emergencia = p.requiereConfirmarEmergencia
          ? `<label style="display:block;margin:6px 0;"><input type="checkbox" id="pxConfEmergencia" /> Confirmo la ceremonia de emergencia (la 7.ª del semestre)</label>` : "";
        $("#pxResultado", ctx.el).innerHTML = `
          <strong style="font-size:13px;">Propuesta para el semestre ${esc(semestre)}: ${p.grupos.length} ceremonia(s) nueva(s)</strong>
          <p class="hint" style="margin:2px 0 6px;">${fmt(p.totalGraduados || 0)} egresados por repartir en <strong>${p.dias} día(s)</strong> (2 ceremonias por día). El semestre ya tiene ${p.ceremoniasExistentes} ceremonia(s). Elige la fecha de cada día y pulsa “Crear ceremonias”. Dentro de cada ceremonia, los asientos van por departamento y luego por carrera.</p>
          ${avisos}${deptos}${grupos}${emergencia}`;

        const aTexto = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
        const habil = (d) => { while (d.getDay() === 0 || d.getDay() === 6) d.setDate(d.getDate() + 1); return d; };
        $("#pxPrimerDia", ctx.el).addEventListener("change", (e) => {
          if (!e.target.value) return;
          const [a, m, d] = e.target.value.split("-").map(Number);
          let dia = habil(new Date(a, m - 1, d));
          $$(".pxDia .pxFecha", ctx.el).forEach((inp) => { inp.value = aTexto(dia); dia = habil(new Date(dia.getFullYear(), dia.getMonth(), dia.getDate() + 1)); });
        });
        $("#pxHoraManana", ctx.el).addEventListener("change", (e) => { estado.horaManana = e.target.value; $$('.pxHora[data-turno="Mañana"]', ctx.el).forEach((x) => { x.value = e.target.value; }); });
        $("#pxHoraTarde", ctx.el).addEventListener("change", (e) => { estado.horaTarde = e.target.value; $$('.pxHora[data-turno="Tarde"]', ctx.el).forEach((x) => { x.value = e.target.value; }); });
      };
    },
    botones: [
      { texto: "Cancelar" },
      { texto: "Crear ceremonias", clase: "btn-primary", onClick: async (ctx) => {
        const p = estado.propuesta;
        if (!p) throw new Error("Primero pulsa “Calcular propuesta”.");
        if (!p.aplicable) throw new Error("Esta propuesta no se puede aplicar tal cual. Revisa los avisos.");
        if (p.requiereConfirmarEmergencia && !$("#pxConfEmergencia", ctx.el).checked)
          throw new Error("Confirma la ceremonia de emergencia marcando la casilla.");

        const corte = (p.horaInicioTarde || 14) * 60;
        const minutos = (h) => { const [hh, mm] = h.split(":").map(Number); return hh * 60 + mm; };
        const fechasDias = $$(".pxDia .pxFecha", ctx.el).map((x) => x.value);
        const repetida = fechasDias.find((f, i) => f && fechasDias.indexOf(f) !== i);
        if (repetida) throw new Error(`La fecha ${repetida} está en dos días distintos: cada día lleva máximo 2 ceremonias (mañana y tarde).`);
        const ceremonias = p.grupos.map((g, i) => {
          const tarjeta = $(`.pxCer[data-g="${i}"]`, ctx.el);
          const fecha = $(".pxFecha", tarjeta.closest(".pxDia")).value, hora = $(".pxHora", tarjeta).value;
          if (!fecha) throw new Error(`Indica la fecha del día ${g.dia}.`);
          if (!hora) throw new Error(`Indica la hora de la ceremonia ${g.numero}.`);
          if (ITT.core.semestreDe(fecha) !== estado.semestre)
            throw new Error(`La fecha del día ${g.dia} no está en el semestre ${estado.semestre}.`);
          if (g.turno === "Mañana" && minutos(hora) >= corte) throw new Error(`La ceremonia ${g.numero} es de la mañana: su hora debe ser antes de las ${p.horaInicioTarde || 14}:00.`);
          if (g.turno === "Tarde" && minutos(hora) < corte) throw new Error(`La ceremonia ${g.numero} es de la tarde: su hora debe ser desde las ${p.horaInicioTarde || 14}:00.`);
          return { fecha, hora, emergencia: g.emergencia, carreras: g.carreras.map((c) => c.carrera) };
        });

        const creadas = await ITT.api.aplicarPropuesta({ ceremonias });
        if (creadas.length) App.eventoId = creadas[0].id;
        await refrescar();
        Toast.show(`${creadas.length} ceremonia(s) creada(s). Ahora sube el Excel en Graduados para repartir a los alumnos.`, "ok", { ms: 6000 });
      } },
    ],
  });
}

function ligarEventos() {
  $("#btnNuevoEvento").addEventListener("click", () => abrirModalEvento());
  const sugerir = $("#btnSugerirCeremonias"); if (sugerir) sugerir.addEventListener("click", abrirModalSugerir);
  const catalogo = $("#btnCatalogoCarreras"); if (catalogo) catalogo.addEventListener("click", abrirModalCatalogo);

  $("#tablaEventos").addEventListener("click", async (e) => {
    const editar = e.target.closest("[data-edit]");
    if (editar) {
      e.stopPropagation();
      const ev = App.eventos.find((x) => x.id === editar.dataset.edit);
      if (ev) abrirModalEvento(ev);
      return;
    }
    const del = e.target.closest("[data-del]");
    if (del) {
      e.stopPropagation();
      const ev = App.eventos.find((x) => x.id === del.dataset.del);
      if (await confirmar(`¿Eliminar “${ev.nombre}”? También se borrarán sus ${ev.totalGraduados} alumnos, códigos QR y registros de acceso.`, { titulo: "Eliminar evento", textoOk: "Eliminar", peligro: true })) {
        await ITT.api.eliminarEvento(ev.id); await refrescar(); Toast.show("Evento eliminado.", "ok");
      }
      return;
    }
    const tr = e.target.closest("tr[data-id]");
    if (tr && tr.dataset.id !== App.eventoId) { await cambiarEvento(tr.dataset.id); Toast.show("Ceremonia seleccionada.", "info", { ms: 1800 }); }
  });
}