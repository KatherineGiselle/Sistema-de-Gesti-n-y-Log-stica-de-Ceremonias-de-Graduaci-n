
ALTER TABLE registro_importacion
    ADD COLUMN correo_electronico VARCHAR(150);


ALTER TABLE evento_carreras
    ADD COLUMN horario_inicio TIME,
    ADD COLUMN horario_fin    TIME;


ALTER TABLE aforo_logistico
    ADD COLUMN id_graduado_asociado INT REFERENCES registro_importacion(id_registro_importacion);

CREATE INDEX idx_aforo_graduado_asociado ON aforo_logistico (id_graduado_asociado);


CREATE TYPE tipo_qr_enum AS ENUM ('GRADUADO', 'ACOMPANANTES');


CREATE TABLE codigo_qr (
    id_qr                    SERIAL PRIMARY KEY,
    id_evento                INT NOT NULL REFERENCES evento(id_evento),
    id_registro_importacion  INT NOT NULL REFERENCES registro_importacion(id_registro_importacion), -- el graduado dueño del correo
    id_carrera               INT NOT NULL REFERENCES catalogo_carreras(id_carrera),
    tipo_qr                  tipo_qr_enum NOT NULL,
    token_qr                 VARCHAR(64) NOT NULL UNIQUE,   -- esto es lo único que se codifica en la imagen QR
    validado                 BOOLEAN NOT NULL DEFAULT FALSE,
    fecha_validacion_acceso  TIMESTAMP,
    correo_envio             VARCHAR(150),
    fecha_envio_correo       TIMESTAMP,
    creado_en                TIMESTAMP NOT NULL DEFAULT now(),
    CONSTRAINT uq_qr_por_graduado_y_tipo UNIQUE (id_registro_importacion, tipo_qr)
);

CREATE INDEX idx_codigo_qr_token ON codigo_qr (token_qr);


CREATE TABLE qr_butacas (
    id_qr      INT NOT NULL REFERENCES codigo_qr(id_qr),
    id_butaca  INT NOT NULL REFERENCES catalogo_butacas(id_butaca),
    PRIMARY KEY (id_qr, id_butaca)
);

-- Verificación:
-- SELECT column_name FROM information_schema.columns WHERE table_name = 'registro_importacion';
-- SELECT column_name FROM information_schema.columns WHERE table_name = 'evento_carreras';
