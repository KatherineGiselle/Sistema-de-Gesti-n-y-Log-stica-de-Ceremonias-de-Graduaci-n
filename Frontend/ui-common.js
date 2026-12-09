const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));
const esc = (s) => String(s == null ? "" : s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const fmt = (n) => Number(n || 0).toLocaleString("es-MX");

const USUARIO = { nombre: "", usuario: "", rol: "", esAdministrador: false };

const App = {
  eventos: [], eventoId: null, evento: null,  
  graduados: [], reservados: {}, stats: null,
  vista: "inicio", vistaMapa: "carreras",
};
const Views = {}; 

const Toast = {
  show(msg, tipo = "info", { accion = null, ms = 4500 } = {}) {
    const t = document.createElement("div");
    t.className = "toast " + tipo;
    t.innerHTML = `<span>${esc(msg)}</span>`;
    if (accion) { const b = document.createElement("button"); b.textContent = accion.texto; b.onclick = () => { accion.onClick(); t.remove(); }; t.appendChild(b); }
    $("#toastRoot").appendChild(t);
    setTimeout(() => t.remove(), ms);
  },
};

const Modal = {
  abrir({ titulo, cuerpo = "", botones = [], ancho = false, alMontar = null, alCerrar = null, enfocar = null }) {
    const previo = document.activeElement;
    if (previo && previo.blur) previo.blur();

    const ov = document.createElement("div");
    ov.className = "modal-overlay";
    ov.innerHTML = `<div class="modal-box ${ancho ? "ancho" : ""}" role="dialog" aria-modal="true" tabindex="-1"><h2>${esc(titulo)}</h2><div class="modal-body">${cuerpo}</div><div class="form-error"></div><div class="modal-actions"></div></div>`;
    const caja = $(".modal-box", ov);
    let abierto = true;
    const ctx = {
      el: ov, body: $(".modal-body", ov),
      error: (m) => { $(".form-error", ov).textContent = m || ""; },
      cerrar: () => {
        if (!abierto) return;
        abierto = false;
        ov.remove();
        document.removeEventListener("keydown", onKey, true);
        if (alCerrar) alCerrar();
        if (!$("#modalRoot .modal-overlay") && previo && previo.isConnected && previo.focus) previo.focus({ preventScroll: true });
      },
    };
    const botonesEl = botones.map((b) => {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = b.clase || "btn-secondary"; btn.textContent = b.texto;
      btn.addEventListener("click", async () => {
        if (btn.disabled || !abierto) return;
        ctx.error(""); btn.disabled = true;
        try { const r = b.onClick ? await b.onClick(ctx) : undefined; if (r !== false) ctx.cerrar(); }
        catch (e) { ctx.error(e.message || String(e)); }
        finally { btn.disabled = false; }
      });
      $(".modal-actions", ov).appendChild(btn);
      return btn;
    });

    const esElDeArriba = () => { const todos = $$("#modalRoot .modal-overlay"); return todos[todos.length - 1] === ov; };
    const enfocables = () => $$("button:not([disabled]), input:not([disabled]):not([type=hidden]), select:not([disabled]), textarea:not([disabled]), a[href], [tabindex]:not([tabindex='-1'])", caja)
      .filter((x) => x.offsetParent !== null);
    function onKey(e) {
      if (!esElDeArriba()) return;                     
      if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); ctx.cerrar(); return; }
      if (e.key === "Tab") {                             
        const lista = enfocables(); if (!lista.length) { e.preventDefault(); caja.focus(); return; }
        const i = lista.indexOf(document.activeElement);
        if (e.shiftKey && (i <= 0)) { e.preventDefault(); lista[lista.length - 1].focus(); }
        else if (!e.shiftKey && (i === -1 || i === lista.length - 1)) { e.preventDefault(); lista[0].focus(); }
        return;
      }
      if (e.key === "Enter" && !caja.contains(document.activeElement)) e.preventDefault();
    }
    document.addEventListener("keydown", onKey, true);
    ov.addEventListener("focusout", () => setTimeout(() => {
      if (abierto && esElDeArriba() && !caja.contains(document.activeElement)) (enfocables()[0] || caja).focus();
    }, 0));

    $("#modalRoot").appendChild(ov);
    if (alMontar) alMontar(ctx);
    const campo = $("input:not([disabled]):not([type=hidden]), select, textarea", ov);
    const destino = campo || (enfocar != null ? botonesEl[enfocar] : botonesEl[botonesEl.length - 1]) || caja;
    destino.focus();
    return ctx;
  },
};

function confirmar(mensaje, { titulo = "Confirmar", textoOk = "Aceptar", peligro = false } = {}) {
  return new Promise((resolve) => {
    Modal.abrir({
      titulo, cuerpo: `<p style="margin:0;font-size:14px;line-height:1.5;">${esc(mensaje)}</p>`,
      botones: [
        { texto: "Cancelar", onClick: () => resolve(false) },
        { texto: textoOk, clase: peligro ? "btn-danger" : "btn-primary", onClick: () => resolve(true) },
      ],
      enfocar: peligro ? 0 : 1,
      alCerrar: () => resolve(false),   
    });
  });
}

async function cargarEventos() {
  App.eventos = await ITT.api.getEventos();
  if (!App.eventos.some((e) => e.id === App.eventoId)) App.eventoId = App.eventos.length ? App.eventos[0].id : null;
  App.evento = App.eventos.find((e) => e.id === App.eventoId) || null;
}
async function cargarDatosEvento() {
  if (!App.evento) { App.graduados = []; App.reservados = {}; App.stats = null; return; }
  const id = App.eventoId;
  const [g, r, s] = await Promise.all([ITT.api.getGraduados(id), ITT.api.getReservados(id), ITT.api.getEstadisticasEvento(id)]);
  App.graduados = g; App.reservados = r; App.stats = s;
}
function rellenarSelectoresEvento() {
  const opts = App.eventos.map((e) => `<option value="${esc(e.id)}">${esc(e.nombre)}</option>`).join("") || `<option value="">(sin ceremonias)</option>`;
  $$(".evento-select").forEach((sel) => { sel.innerHTML = opts; sel.value = App.eventoId || ""; });
}
function renderVistaActual() { const v = Views[App.vista]; if (v && v.render) return v.render(); }

async function refrescar({ eventos = true } = {}) {
  try {
    if (eventos) await cargarEventos();
    await cargarDatosEvento();
    rellenarSelectoresEvento();
    await renderVistaActual();
  } catch (e) { console.error(e); Toast.show(e.message || String(e), "error"); }
}
async function cambiarEvento(id) {
  App.eventoId = id; App.evento = App.eventos.find((e) => e.id === id) || null;
  await refrescar({ eventos: false });
}
async function mostrarVista(nombre) {
  const anterior = Views[App.vista];
  if (anterior && anterior.salir) anterior.salir();
  App.vista = nombre;
  $$(".content").forEach((s) => s.classList.add("hidden"));
  $("#view-" + nombre).classList.remove("hidden");
  $$(".nav-item").forEach((b) => b.classList.toggle("active", b.dataset.view === nombre));
  await refrescar({ eventos: true });
  if (Views[nombre] && Views[nombre].entrar) Views[nombre].entrar();
}

function tarjetasStats(s) {
  if (!s) return "";
  const c = (label, valor) => `<div class="stat-card"><div class="stat-label">${label}</div><div class="stat-value">${fmt(valor)}</div></div>`;
  return c("Graduados", s.graduados) + c("Invitados autorizados", s.invitados) + c("Asientos disponibles", s.asientosDisponibles) + c("Asistentes registrados", s.asistentes.total);
}
function sinEvento(contenedorId) {
  const el = document.getElementById(contenedorId);
  if (el) el.innerHTML = `<p class="empty-state">No hay ceremonias. Crea una en el módulo Eventos.</p>`;
}
function ligarSelectoresEvento() {
  document.addEventListener("change", (e) => {
    if (e.target.classList && e.target.classList.contains("evento-select")) cambiarEvento(e.target.value);
  });
}