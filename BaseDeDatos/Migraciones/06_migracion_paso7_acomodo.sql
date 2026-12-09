BEGIN;

ALTER TABLE evento ALTER COLUMN pases_por_graduado TYPE NUMERIC(20,15);

CREATE INDEX IF NOT EXISTS idx_registro_importacion_carga ON registro_importacion (id_carga);
CREATE INDEX IF NOT EXISTS idx_registro_importacion_matricula ON registro_importacion (matricula_institucional);

COMMIT;

-- VERIFICACIÓN (debe devolver: 20 | 15 | 2)
SELECT
  (SELECT numeric_precision FROM information_schema.columns
    WHERE table_name = 'evento' AND column_name = 'pases_por_graduado')  AS precision_pases,
  (SELECT numeric_scale FROM information_schema.columns
    WHERE table_name = 'evento' AND column_name = 'pases_por_graduado')  AS decimales_pases,
  (SELECT count(*) FROM pg_indexes
    WHERE indexname IN ('idx_registro_importacion_carga','idx_registro_importacion_matricula')) AS indices_nuevos;
