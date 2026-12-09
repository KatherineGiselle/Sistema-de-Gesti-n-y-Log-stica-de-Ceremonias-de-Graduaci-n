BEGIN;


ALTER TABLE evento_carreras
    ADD COLUMN IF NOT EXISTS orden INT NOT NULL DEFAULT 0;


ALTER TABLE evento
    ADD COLUMN IF NOT EXISTS pases_fuente VARCHAR(10);

INSERT INTO catalogo_carreras (clave_numerica, clave_carrera, nombre_carrera, nombre_corto, id_departamento)
SELECT NULL, NULL, 'INGENIERIA EN CIBERSEGURIDAD', 'ING. CIBERSEGURIDAD',
       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'SISTEMAS Y COMPUTACION')
WHERE NOT EXISTS (SELECT 1 FROM catalogo_carreras WHERE nombre_carrera = 'INGENIERIA EN CIBERSEGURIDAD');

INSERT INTO catalogo_carreras (clave_numerica, clave_carrera, nombre_carrera, nombre_corto, id_departamento)
SELECT NULL, NULL, 'INGENIERIA EN INTELIGENCIA ARTIFICIAL', 'ING. INTELIGENCIA ART.',
       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'SISTEMAS Y COMPUTACION')
WHERE NOT EXISTS (SELECT 1 FROM catalogo_carreras WHERE nombre_carrera = 'INGENIERIA EN INTELIGENCIA ARTIFICIAL');

COMMIT;

-- VERIFICACIÓN (debe devolver: 1 | 1 | 25 | 2)
SELECT
  (SELECT count(*) FROM information_schema.columns WHERE table_name = 'evento_carreras' AND column_name = 'orden') AS col_orden,
  (SELECT count(*) FROM information_schema.columns WHERE table_name = 'evento' AND column_name = 'pases_fuente')  AS col_pases_fuente,
  (SELECT count(*) FROM catalogo_carreras)                                                                       AS total_carreras,
  (SELECT count(*) FROM catalogo_carreras WHERE nombre_carrera IN ('INGENIERIA EN CIBERSEGURIDAD','INGENIERIA EN INTELIGENCIA ARTIFICIAL')) AS carreras_nuevas;
