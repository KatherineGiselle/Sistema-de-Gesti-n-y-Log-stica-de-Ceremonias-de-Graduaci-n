BEGIN;

ALTER TABLE usuario
    ADD COLUMN IF NOT EXISTS saludo VARCHAR(12) NOT NULL DEFAULT 'NEUTRAL';

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'usuario_saludo_valido') THEN
        ALTER TABLE usuario
            ADD CONSTRAINT usuario_saludo_valido CHECK (saludo IN ('BIENVENIDO', 'BIENVENIDA', 'NEUTRAL'));
    END IF;
END $$;

COMMIT;

-- VERIFICACIÓN (debe devolver: 1 | 1)
SELECT
  (SELECT count(*) FROM information_schema.columns
    WHERE table_name = 'usuario' AND column_name = 'saludo')               AS col_saludo,
  (SELECT count(*) FROM pg_constraint WHERE conname = 'usuario_saludo_valido') AS regla_saludo;
