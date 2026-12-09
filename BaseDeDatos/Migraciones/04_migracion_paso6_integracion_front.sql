BEGIN;

ALTER TABLE registro_importacion
    ADD COLUMN IF NOT EXISTS apellido_paterno   VARCHAR(80),
    ADD COLUMN IF NOT EXISTS apellido_materno   VARCHAR(80),
    ADD COLUMN IF NOT EXISTS nombre_pila        VARCHAR(80),
    ADD COLUMN IF NOT EXISTS promedio           NUMERIC(5,2),
    ADD COLUMN IF NOT EXISTS invitados_asignados INT NOT NULL DEFAULT 0,   -- boletos de invitados (0 a 3)
    ADD COLUMN IF NOT EXISTS invitados_manual   BOOLEAN NOT NULL DEFAULT FALSE,  -- true = coordinación lo cambió a mano
    ADD COLUMN IF NOT EXISTS asiento_fijo       BOOLEAN NOT NULL DEFAULT FALSE;  -- true = asiento asignado a mano

ALTER TABLE registro_importacion
    DROP CONSTRAINT IF EXISTS ck_registro_invitados_rango;
ALTER TABLE registro_importacion
    ADD CONSTRAINT ck_registro_invitados_rango
    CHECK (invitados_asignados BETWEEN 0 AND 3);


ALTER TABLE evento
    ADD COLUMN IF NOT EXISTS pases_por_graduado         NUMERIC(6,3),          
    ADD COLUMN IF NOT EXISTS minutos_apertura_acceso    INT NOT NULL DEFAULT 30, 
    ADD COLUMN IF NOT EXISTS entrada_general_abierta_en TIMESTAMP,              
    ADD COLUMN IF NOT EXISTS semestre                   VARCHAR(8);            


ALTER TABLE codigo_qr
    ADD COLUMN IF NOT EXISTS estacion_validacion VARCHAR(60);


CREATE TABLE IF NOT EXISTS acceso_escaneo (
    id_escaneo      SERIAL PRIMARY KEY,
    id_evento       INT REFERENCES evento(id_evento),
    id_qr           INT REFERENCES codigo_qr(id_qr),        
    token_recibido  VARCHAR(64) NOT NULL,
    resultado       VARCHAR(40) NOT NULL,                     
    estacion        VARCHAR(60),                               
    personas        INT NOT NULL DEFAULT 0,                    
    fecha_escaneo   TIMESTAMP NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS idx_acceso_escaneo_evento ON acceso_escaneo (id_evento, fecha_escaneo);
CREATE INDEX IF NOT EXISTS idx_acceso_escaneo_qr     ON acceso_escaneo (id_qr);


CREATE TABLE IF NOT EXISTS asiento_reservado_nombre (
    id_reservado     SERIAL PRIMARY KEY,
    id_evento        INT NOT NULL REFERENCES evento(id_evento),
    id_butaca        INT NOT NULL REFERENCES catalogo_butacas(id_butaca),
    nombre_completo  VARCHAR(150) NOT NULL,
    cargo            VARCHAR(120),
    creado_en        TIMESTAMP NOT NULL DEFAULT now(),
    CONSTRAINT uq_reservado_por_evento_y_butaca UNIQUE (id_evento, id_butaca)
);

COMMIT;

SELECT
  (SELECT count(*) FROM information_schema.columns
    WHERE table_name = 'registro_importacion'
      AND column_name IN ('apellido_paterno','apellido_materno','nombre_pila','promedio',
                          'invitados_asignados','invitados_manual','asiento_fijo'))  AS cols_registro_importacion,
  (SELECT count(*) FROM information_schema.columns
    WHERE table_name = 'evento'
      AND column_name IN ('pases_por_graduado','minutos_apertura_acceso',
                          'entrada_general_abierta_en','semestre'))                  AS cols_evento,
  (SELECT count(*) FROM information_schema.columns
    WHERE table_name = 'codigo_qr' AND column_name = 'estacion_validacion')          AS col_codigo_qr,
  (SELECT count(*) FROM acceso_escaneo)                                              AS filas_acceso_escaneo,
  (SELECT count(*) FROM asiento_reservado_nombre)                                    AS filas_reservados;
