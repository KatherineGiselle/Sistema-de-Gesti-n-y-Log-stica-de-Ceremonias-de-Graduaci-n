const Butacas = {
  lista: [],
  cargadas: false,

  async cargar() {
    try { this.lista = await ITT.api.getButacasMalEstado(); this.cargadas = true; }
    catch (e) { this.lista = []; }   
    this.marcarPlano();
  },

  porClave() { return new Map(this.lista.map((b) => [b.asiento, b])); },

  marcarPlano() {
    const mapa = document.getElementById("seatMapAsientos");
    if (!mapa) return;
    const rotas = this.porClave();
    mapa.querySelectorAll(".butaca-mal-estado").forEach((el) => el.classList.remove("butaca-mal-estado"));
    if (!rotas.size) return;
    mapa.querySelectorAll("*").forEach((el) => {
      const candidatos = [...Object.values(el.dataset || {}), (el.getAttribute("title") || "").split(/[\s·:—-]/)[0]];
      const clave = candidatos.find((v) => v && rotas.has(String(v).trim().toUpperCase()));
      if (!clave) return;
      const b = rotas.get(String(clave).trim().toUpperCase());
      el.classList.add("butaca-mal-estado");
      el.setAttribute("title", `${b.asiento} · Fuera de servicio: ${b.motivo}`);
    });
  },
};

(function estilos() {
  const s = document.createElement("style");
  s.textContent = `
    .butaca-mal-estado { position: relative; opacity: .45; cursor: not-allowed !important; filter: grayscale(1); }
    .butaca-mal-estado::after { content: "✕"; position: absolute; inset: 0; display: flex; align-items: center; justify-content: center;
      color: #c0392b; font-weight: 800; font-size: 1.05em; line-height: 1; pointer-events: none; }
    .mal-estado-tabla td, .mal-estado-tabla th { padding: 6px 8px; text-align: left; font-size: 13px; }
    .mal-estado-movidos { background: #fff7e6; border: 1px solid #f2c14e; border-radius: 8px; padding: 10px 12px; margin: 10px 0; font-size: 13px; }`;
  document.head.appendChild(s);
})();

(function observarPlano() {
  const iniciar = () => {
    const mapa = document.getElementById("seatMapAsientos");
    if (!mapa) return;
    let pendiente = false;
    new MutationObserver(() => {
      if (pendiente) return;
      pendiente = true;
      requestAnimationFrame(async () => { pendiente = false; if (!Butacas.cargadas) await Butacas.cargar(); else Butacas.marcarPlano(); });
    }).observe(mapa, { childList: true, subtree: true });
  };
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", iniciar); else iniciar();
})();

function abrirModalMalEstado() {
  const admin = !!(Auth.sesion && Auth.sesion.esAdministrador);
  Modal.abrir({
    titulo: "Butacas en mal estado", ancho: true,
    cuerpo: `
      <p class="hint" style="margin:0 0 10px;">Una butaca marcada aquí <strong>no se usa en ninguna ceremonia</strong>: el acomodo la salta y no se puede asignar a mano.
        Si en una ceremonia de hoy en adelante ya había alguien sentado ahí, se mueve <strong>solo a esa persona</strong> a la butaca libre más cercana de la misma zona.</p>
      ${admin ? `
      <div class="form-grid" style="align-items:end;">
        <label class="field">Asiento<input id="meAsiento" placeholder="Ej. C5" maxlength="6" style="text-transform:uppercase;" /></label>
        <label class="field">Motivo<input id="meMotivo" placeholder="Ej. respaldo roto" maxlength="200" /></label>
        <button type="button" id="meMarcar" class="btn-danger">Marcar en mal estado</button>
      </div>` : `<p class="hint">Solo un administrador puede marcar o quitar butacas.</p>`}
      <div id="meResultado"></div>
      <div id="meLista" style="max-height:45vh;overflow:auto;margin-top:8px;"></div>`,
    botones: [{ texto: "Cerrar" }],
    alMontar: (ctx) => {
      const pintarLista = () => {
        const l = Butacas.lista;
        $("#meLista", ctx.el).innerHTML = !l.length
          ? `<p class="hint">✓ No hay butacas en mal estado.</p>`
          : `<table class="data-table compacta mal-estado-tabla"><thead><tr><th>Asiento</th><th>Zona</th><th>Motivo</th><th>Desde</th>${admin ? "<th></th>" : ""}</tr></thead><tbody>` +
            l.map((b) => `<tr><td><strong>${esc(b.asiento)}</strong></td><td>${esc(b.zona)}</td><td>${esc(b.motivo)}</td><td class="nw">${esc(b.fecha)}</td>
              ${admin ? `<td><button type="button" class="btn-ghost" data-reparada="${esc(b.asiento)}">Ya se reparó</button></td>` : ""}</tr>`).join("") +
            `</tbody></table>`;
      };
      Butacas.cargar().then(pintarLista);

      if (admin) {
        const marcar = async () => {
          const asiento = $("#meAsiento", ctx.el).value.trim().toUpperCase(), motivo = $("#meMotivo", ctx.el).value.trim();
          if (!asiento) return ctx.error("Escribe el asiento (por ejemplo C5).");
          ctx.error(""); const boton = $("#meMarcar", ctx.el); boton.disabled = true;
          try {
            const r = await ITT.api.marcarButacaMalEstado(asiento, motivo);
            $("#meAsiento", ctx.el).value = ""; $("#meMotivo", ctx.el).value = "";
            $("#meResultado", ctx.el).innerHTML = r.movidos && r.movidos.length
              ? `<div class="mal-estado-movidos"><strong>Butaca ${esc(r.butaca.asiento)} marcada.</strong> Se movió a:<br>${r.movidos.map((m) =>
                  `• ${esc(m.persona)} (${m.tipo === "Graduado" ? "graduado" : "reservado"}) de ${esc(m.de)} a <strong>${esc(m.a)}</strong> en “${esc(m.ceremonia)}”`).join("<br>")}
                  <br><em>Si ya les habías enviado su invitación, reenvíasela para que vean su nuevo asiento.</em></div>`
              : `<p class="hint">✓ Butaca ${esc(r.butaca.asiento)} marcada. No había nadie sentado ahí.</p>`;
            Toast.show(`Butaca ${r.butaca.asiento} en mal estado${r.movidos.length ? ` · ${r.movidos.length} persona(s) movida(s)` : ""}.`, "ok", { ms: 5000 });
            await Butacas.cargar(); pintarLista();
            if (App.vista === "asientos") await refrescar({ eventos: false });
          } catch (e) { ctx.error(e.message || String(e)); }
          finally { boton.disabled = false; }
        };
        $("#meMarcar", ctx.el).addEventListener("click", marcar);
        $("#meMotivo", ctx.el).addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); marcar(); } });
        $("#meLista", ctx.el).addEventListener("click", async (e) => {
          const asiento = e.target.dataset && e.target.dataset.reparada;
          if (!asiento) return;
          const ok = await confirmar(`¿La butaca ${asiento} ya se reparó? Volverá a usarse en los próximos acomodos.`, { titulo: "Butaca reparada", textoOk: "Sí, ya se reparó" });
          if (!ok) return;
          try {
            await ITT.api.quitarButacaMalEstado(asiento);
            Toast.show(`Butaca ${asiento} disponible otra vez.`, "ok");
            await Butacas.cargar(); pintarLista();
            if (App.vista === "asientos") await refrescar({ eventos: false });
          } catch (err) { Toast.show(err.message || String(err), "error"); }
        });
      }
    },
  });
}

(function ligar() {
  const iniciar = () => { const b = document.getElementById("btnMalEstado"); if (b) b.addEventListener("click", abrirModalMalEstado); };
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", iniciar); else iniciar();
})();