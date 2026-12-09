(async function iniciar() {
  ITT.api.alPerderSesion = (codigo) => Auth.perdida(codigo);
  await Auth.iniciar();
  $("#userName").textContent = USUARIO.nombre;

  try { await cargarCarreras(); }
  catch (e) { App.carreras = ITT.core.CARRERAS; Toast.show("No pude cargar el catálogo de carreras: " + e.message, "error"); }

  $$(".nav-item").forEach((b) => b.addEventListener("click", () => mostrarVista(b.dataset.view)));
  $("#btnCerrarSesion").addEventListener("click", () => Auth.cerrarSesion());
  ligarSelectoresEvento(); ligarInicio(); ligarEventos(); ligarGraduados(); ligarAsientos(); ligarQR(); ligarCelulares(); ligarUsuarios(); ligarCorreos();
  await mostrarVista("inicio");
})();