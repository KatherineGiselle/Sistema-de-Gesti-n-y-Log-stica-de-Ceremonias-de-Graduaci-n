BEGIN;

ALTER TABLE usuario ADD COLUMN IF NOT EXISTS correo VARCHAR(150) NULL;

CREATE TABLE IF NOT EXISTS configuracion_correo (
    id                       SMALLINT     PRIMARY KEY DEFAULT 1 CHECK (id = 1),
    proveedor                VARCHAR(20)  NOT NULL DEFAULT 'MICROSOFT' CHECK (proveedor IN ('MICROSOFT', 'SMTP')),
    correo_remitente         VARCHAR(150) NULL,
    nombre_remitente         VARCHAR(120) NOT NULL DEFAULT 'Instituto Tecnológico de Tijuana',
    correo_respuesta         VARCHAR(150) NULL,
    smtp_servidor            VARCHAR(120) NULL,
    smtp_puerto              INT          NOT NULL DEFAULT 587,
    smtp_usuario             VARCHAR(150) NULL,
    ms_inquilino             VARCHAR(80)  NOT NULL DEFAULT 'organizations',
    ms_id_aplicacion         VARCHAR(80)  NULL,
    plantilla_correo_alumno  VARCHAR(150) NOT NULL DEFAULT 'L{control}@tectijuana.edu.mx',
    segundos_entre_correos   NUMERIC(5,2) NOT NULL DEFAULT 2.5,
    cuenta_conectada         VARCHAR(150) NULL,
    equipo_conectado         VARCHAR(80)  NULL,
    conectado_en             TIMESTAMP    NULL,
    actualizado_por          INT          NULL REFERENCES usuario(id_usuario),
    actualizado_en           TIMESTAMP    NULL
);
INSERT INTO configuracion_correo (id) VALUES (1) ON CONFLICT (id) DO NOTHING;

CREATE TABLE IF NOT EXISTS envio_correo (
    id_envio                 SERIAL PRIMARY KEY,
    id_evento                INT          NOT NULL REFERENCES evento(id_evento) ON DELETE CASCADE,
    id_registro_importacion  INT          NOT NULL REFERENCES registro_importacion(id_registro_importacion) ON DELETE CASCADE,
    correo_destino           VARCHAR(150) NOT NULL,
    estado                   VARCHAR(10)  NOT NULL CHECK (estado IN ('ENVIADO', 'ERROR')),
    detalle                  VARCHAR(300) NULL,
    enviado_en               TIMESTAMP    NOT NULL DEFAULT now(),
    enviado_por              INT          NULL REFERENCES usuario(id_usuario)
);
CREATE INDEX IF NOT EXISTS ix_envio_correo_graduado ON envio_correo (id_registro_importacion, id_envio DESC);
CREATE INDEX IF NOT EXISTS ix_envio_correo_evento   ON envio_correo (id_evento);

COMMIT;

-- Verificación: debe dar  1 | 1 | 1
SELECT
  (SELECT count(*) FROM information_schema.columns WHERE table_name = 'usuario' AND column_name = 'correo') AS correo_usuario,
  (SELECT count(*) FROM configuracion_correo)                                                             AS configuracion,
  (SELECT count(*) FROM information_schema.tables WHERE table_name = 'envio_correo')                       AS historial;
