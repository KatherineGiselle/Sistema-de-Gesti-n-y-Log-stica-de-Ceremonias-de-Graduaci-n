-- =====================================================================
-- MIGRACIÓN PASO 12 — Carreras presenciales Y virtuales
-- Base de datos: Teatro_calafornix
-- Ejecutar DESPUÉS de la migración del paso 11. Es segura de repetir.
-- =====================================================================
-- Gestión Empresarial, Sistemas Computacionales e Industrial Semipresencial
-- existen en las dos modalidades. Antes solo estaba la virtual; ahora:
--   * la carrera original vuelve a ser PRESENCIAL;
--   * se agrega una carrera aparte "... - virtual" con el mismo departamento,
--     que aparece en la lista justo debajo de la presencial.
--   * si la presencial ya está en una ceremonia, la virtual se agrega a esa
--     misma ceremonia (se gradúan juntas; se puede cambiar en Eventos).

BEGIN;

-- 1) Las tres carreras originales son presenciales.
UPDATE catalogo_carreras SET es_virtual = FALSE
 WHERE nombre_carrera IN ('INGENIERIA EN GESTION EMPRESARIAL',
                          'INGENIERIA EN SISTEMAS COMPUTACIONALES',
                          'INGENIERIA INDUSTRIAL SEMIPRESENCIAL');

-- 2) Las tres versiones virtuales (copian departamento y lugar en la lista).
INSERT INTO catalogo_carreras (nombre_carrera, nombre_corto, id_departamento, nombre_front, orden_front, es_virtual)
SELECT v.nombre_virtual,
       left(coalesce(p.nombre_corto, p.nombre_carrera), 26) || ' (V)',
       p.id_departamento,
       v.front_virtual,
       p.orden_front,
       TRUE
  FROM (VALUES
    ('INGENIERIA EN GESTION EMPRESARIAL',      'INGENIERIA EN GESTION EMPRESARIAL VIRTUAL',      'Ing. en Gestión Empresarial - virtual'),
    ('INGENIERIA EN SISTEMAS COMPUTACIONALES', 'INGENIERIA EN SISTEMAS COMPUTACIONALES VIRTUAL', 'Ing. en Sistemas Computacionales - virtual'),
    ('INGENIERIA INDUSTRIAL SEMIPRESENCIAL',   'INGENIERIA INDUSTRIAL SEMIPRESENCIAL VIRTUAL',   'Ing. Industrial Semipresencial - virtual')
  ) AS v(nombre_presencial, nombre_virtual, front_virtual)
  JOIN catalogo_carreras p ON p.nombre_carrera = v.nombre_presencial
 WHERE NOT EXISTS (SELECT 1 FROM catalogo_carreras x WHERE x.nombre_carrera = v.nombre_virtual);

-- Nombre en pantalla de las virtuales (por si ya se había corrido una versión anterior de este script).
UPDATE catalogo_carreras c
   SET nombre_front = v.front_virtual
  FROM (VALUES
    ('INGENIERIA EN GESTION EMPRESARIAL VIRTUAL',      'Ing. en Gestión Empresarial - virtual'),
    ('INGENIERIA EN SISTEMAS COMPUTACIONALES VIRTUAL', 'Ing. en Sistemas Computacionales - virtual'),
    ('INGENIERIA INDUSTRIAL SEMIPRESENCIAL VIRTUAL',   'Ing. Industrial Semipresencial - virtual')
  ) AS v(nombre_virtual, front_virtual)
 WHERE c.nombre_carrera = v.nombre_virtual;

-- 3) Ceremonias que ya tienen la presencial: se les agrega la virtual.
INSERT INTO evento_carreras (id_evento, id_carrera, orden)
SELECT ec.id_evento, cv.id_carrera, ec.orden
  FROM evento_carreras ec
  JOIN catalogo_carreras cp ON cp.id_carrera = ec.id_carrera
  JOIN catalogo_carreras cv ON cv.nombre_carrera = cp.nombre_carrera || ' VIRTUAL'
 WHERE cp.nombre_carrera IN ('INGENIERIA EN GESTION EMPRESARIAL',
                             'INGENIERIA EN SISTEMAS COMPUTACIONALES',
                             'INGENIERIA INDUSTRIAL SEMIPRESENCIAL')
ON CONFLICT (id_evento, id_carrera) DO NOTHING;

COMMIT;

-- VERIFICACIÓN (debe devolver: 26 | 3)
SELECT
  (SELECT count(*) FROM catalogo_carreras WHERE nombre_front IS NOT NULL) AS carreras_en_front,
  (SELECT count(*) FROM catalogo_carreras WHERE es_virtual)               AS virtuales;
