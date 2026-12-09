BEGIN;

ALTER TABLE catalogo_carreras
    ADD COLUMN IF NOT EXISTS nombre_front VARCHAR(120),
    ADD COLUMN IF NOT EXISTS orden_front  INT,
    ADD COLUMN IF NOT EXISTS es_virtual   BOOLEAN NOT NULL DEFAULT FALSE;

UPDATE catalogo_carreras c
   SET nombre_front = v.nombre_front, orden_front = v.orden
  FROM (VALUES
    ('ARQUITECTURA', 'Arquitectura', 1),
    ('CONTADOR PUBLICO', 'Contador Público', 2),
    ('INGENIERIA AERONAUTICA', 'Ing. Aeronáutica', 3),
    ('INGENIERIA AMBIENTAL', 'Ing. Ambiental', 4),
    ('INGENIERIA BIOMEDICA', 'Ing. Biomédica', 5),
    ('INGENIERIA BIOQUIMICA', 'Ing. Bioquímica', 6),
    ('INGENIERIA CIVIL', 'Ing. Civil', 7),
    ('INGENIERIA ELECTROMECANICA', 'Ing. Electromecánica', 8),
    ('INGENIERIA ELECTRONICA', 'Ing. Electrónica', 9),
    ('INGENIERIA EN DISEÑO INDUSTRIAL', 'Ing. en Diseño Industrial', 10),
    ('INGENIERIA EN GESTION EMPRESARIAL', 'Ing. en Gestión Empresarial', 11),
    ('INGENIERIA EN LOGISTICA', 'Ing. en Logística', 12),
    ('INGENIERIA EN NANOTECNOLOGIA', 'Ing. en Nanotecnología', 13),
    ('INGENIERIA EN SISTEMAS COMPUTACIONALES', 'Ing. en Sistemas Computacionales', 14),
    ('INGENIERIA EN TECNOLOGIAS DE LA INFORMACION Y COMUNICACIONES', 'Ing. en Tecnologías de la Información y Comunicaciones', 15),
    ('INGENIERIA INDUSTRIAL', 'Ing. Industrial', 16),
    ('INGENIERIA INDUSTRIAL SEMIPRESENCIAL', 'Ing. Industrial Semipresencial', 17),
    ('INGENIERIA INFORMATICA', 'Ing. Informática', 18),
    ('INGENIERIA MECANICA', 'Ing. Mecánica', 19),
    ('INGENIERIA QUIMICA', 'Ing. Química', 20),
    ('LICENCIATURA EN ADMINISTRACION', 'Lic. en Administración', 21),
    ('INGENIERIA EN CIBERSEGURIDAD', 'Ing. en Ciberseguridad', 22),
    ('INGENIERIA EN INTELIGENCIA ARTIFICIAL', 'Ing. en Inteligencia Artificial', 23)
  ) AS v(nombre_carrera, nombre_front, orden)
 WHERE c.nombre_carrera = v.nombre_carrera;

UPDATE catalogo_carreras SET es_virtual = TRUE
 WHERE nombre_carrera IN ('INGENIERIA EN SISTEMAS COMPUTACIONALES',
                          'INGENIERIA INDUSTRIAL SEMIPRESENCIAL',
                          'INGENIERIA EN GESTION EMPRESARIAL');

INSERT INTO catalogo_departamentos (nombre_departamento)
SELECT 'POR ASIGNAR'
 WHERE NOT EXISTS (SELECT 1 FROM catalogo_departamentos WHERE nombre_departamento = 'POR ASIGNAR');

ALTER TABLE evento
    ADD COLUMN IF NOT EXISTS es_emergencia BOOLEAN NOT NULL DEFAULT FALSE;

COMMIT;

-- VERIFICACIÓN (debe devolver: 23 | 3 | 1 | 1)
SELECT
  (SELECT count(*) FROM catalogo_carreras WHERE nombre_front IS NOT NULL)            AS carreras_en_front,
  (SELECT count(*) FROM catalogo_carreras WHERE es_virtual)                          AS virtuales,
  (SELECT count(*) FROM information_schema.columns
    WHERE table_name = 'evento' AND column_name = 'es_emergencia')                   AS col_emergencia,
  (SELECT count(*) FROM catalogo_departamentos WHERE nombre_departamento = 'POR ASIGNAR') AS depto_por_asignar;
