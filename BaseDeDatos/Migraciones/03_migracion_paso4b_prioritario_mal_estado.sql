ALTER TYPE tipo_qr_enum ADD VALUE IF NOT EXISTS 'PRIORITARIO';


ALTER TABLE registro_importacion
    ADD COLUMN acompanantes_prioritarios INT NOT NULL DEFAULT 0
        CHECK (acompanantes_prioritarios >= 0);


CREATE TABLE butacas_mal_estado (
    identificador_butaca  VARCHAR(10)  PRIMARY KEY,         -- ej. 'C-05'
    motivo                VARCHAR(200) NOT NULL DEFAULT 'Sin especificar',
    fecha_reporte         TIMESTAMP    NOT NULL DEFAULT now()
);

-- Verificación:
-- SELECT unnest(enum_range(NULL::tipo_qr_enum));   -- debe mostrar GRADUADO, ACOMPANANTES, PRIORITARIO
-- SELECT column_name FROM information_schema.columns WHERE table_name = 'registro_importacion';
-- SELECT * FROM butacas_mal_estado;                -- vacía
