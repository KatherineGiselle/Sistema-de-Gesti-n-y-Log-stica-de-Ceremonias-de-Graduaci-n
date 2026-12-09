CREATE TYPE zona_funcional_enum AS ENUM (
    'ACCESIBILIDAD_PRIORITARIA',
    'COORDINACION_PADRINOS',
    'TRANSMISION_TECNICA',
    'GENERAL'
);

CREATE TYPE estado_ocupacion_enum AS ENUM ('LIBRE','OCUPADA','BLOQUEADA');

CREATE TYPE tipo_ocupante_enum AS ENUM (
    'GRADUADO',
    'ACOMPANANTE_FAMILIAR',
    'COORDINADOR',
    'PADRINO_MADRINA',
    'ACCESIBILIDAD_PRIORITARIA',
    'EQUIPO_TECNICO'
);

CREATE TYPE estatus_procesamiento_enum AS ENUM ('EN_PROCESO','COMPLETADO','ERROR');

CREATE TABLE configuracion_filas (
    id_fila                    SERIAL PRIMARY KEY,
    fila                        CHAR(1)     NOT NULL UNIQUE,
    numero_asiento_inicial      INT         NOT NULL,
    numero_asiento_final        INT         NOT NULL,
    orden_visualizacion         INT         NOT NULL,
    CONSTRAINT chk_rango_valido CHECK (numero_asiento_final >= numero_asiento_inicial)
);

INSERT INTO configuracion_filas (fila, numero_asiento_inicial, numero_asiento_final, orden_visualizacion) VALUES
('A', 1, 26, 1), ('B', 1, 25, 2), ('C', 1, 28, 3), ('D', 1, 29, 4),
('E', 1, 30, 5), ('F', 1, 31, 6), ('G', 1, 33, 7), ('H', 1, 32, 8),
('I', 1, 34, 9), ('J', 1, 35, 10), ('K', 1, 36, 11), ('L', 1, 37, 12),
('M', 1, 40, 13), ('N', 1, 37, 14), ('Ñ', 1, 40, 15), ('O', 1, 42, 16);

CREATE TABLE catalogo_butacas (
    id_butaca               SERIAL PRIMARY KEY,
    fila                     CHAR(1)     NOT NULL,
    numero_asiento           INT         NOT NULL,
    identificador_butaca     VARCHAR(10) NOT NULL,
    zona_funcional           zona_funcional_enum NOT NULL DEFAULT 'GENERAL',
    estado_ocupacion         estado_ocupacion_enum NOT NULL DEFAULT 'LIBRE',
    CONSTRAINT uq_catalogo_fila_numero UNIQUE (fila, numero_asiento),
    CONSTRAINT uq_catalogo_identificador UNIQUE (identificador_butaca)
);

CREATE INDEX idx_catalogo_zona   ON catalogo_butacas (zona_funcional);
CREATE INDEX idx_catalogo_estado ON catalogo_butacas (estado_ocupacion);

CREATE TABLE evento (
    id_evento                      SERIAL PRIMARY KEY,
    nombre_evento                   VARCHAR(150) NOT NULL,
    fecha_ceremonia                 TIMESTAMP    NOT NULL,
    capacidad_total_recinto         INT          NOT NULL DEFAULT 535,
    total_graduados_registrados     INT          NOT NULL DEFAULT 0,
    multiplicador_acompanantes      NUMERIC(3,1) NOT NULL DEFAULT 2.0,
    total_acompanantes_calculado    INT          NOT NULL DEFAULT 0,
    fecha_registro_evento           TIMESTAMP    NOT NULL DEFAULT now()
);

CREATE TABLE carga_datos (
    id_carga                     SERIAL PRIMARY KEY,
    id_evento                     INT NOT NULL REFERENCES evento(id_evento),
    nombre_archivo_origen         VARCHAR(255) NOT NULL,
    fecha_procesamiento           TIMESTAMP DEFAULT now(),
    total_registros_procesados    INT NOT NULL DEFAULT 0,
    estatus_procesamiento         estatus_procesamiento_enum NOT NULL DEFAULT 'EN_PROCESO',
    detalle_error                  VARCHAR(500)
);

CREATE TABLE registro_importacion (
    id_registro_importacion     SERIAL PRIMARY KEY,
    id_carga                     INT NOT NULL REFERENCES carga_datos(id_carga),
    matricula_institucional      VARCHAR(20),
    nombre_completo               VARCHAR(150) NOT NULL,
    tipo_persona                  tipo_ocupante_enum NOT NULL,
    programa_educativo            VARCHAR(120)
);

CREATE TABLE aforo_logistico (
    id_registro_aforo        SERIAL PRIMARY KEY,
    id_evento                 INT NOT NULL REFERENCES evento(id_evento),
    id_butaca                 INT NOT NULL REFERENCES catalogo_butacas(id_butaca),
    id_registro_importacion   INT REFERENCES registro_importacion(id_registro_importacion),
    tipo_ocupante              tipo_ocupante_enum NOT NULL,
    nombre_completo_ocupante  VARCHAR(150),
    matricula_institucional   VARCHAR(20),
    codigo_qr                 VARCHAR(255) UNIQUE,          -- token único codificado en el QR (ver RF-07)
    qr_validado                BOOLEAN NOT NULL DEFAULT FALSE,
    fecha_validacion_acceso   TIMESTAMP,
    fecha_asignacion          TIMESTAMP NOT NULL DEFAULT now(),
    CONSTRAINT uq_aforo_evento_butaca UNIQUE (id_evento, id_butaca)
);

CREATE INDEX idx_aforo_evento_tipo ON aforo_logistico (id_evento, tipo_ocupante);
CREATE INDEX idx_aforo_codigo_qr   ON aforo_logistico (codigo_qr);

CREATE OR REPLACE FUNCTION poblar_catalogo_butacas()
RETURNS VOID AS $$
BEGIN
    DELETE FROM catalogo_butacas;

    INSERT INTO catalogo_butacas (fila, numero_asiento, identificador_butaca, zona_funcional, estado_ocupacion)
    SELECT
        cf.fila,
        numero,
        cf.fila || '-' || LPAD(numero::TEXT, 2, '0'),
        CASE
            WHEN cf.fila = 'A' AND numero BETWEEN 1 AND 18 THEN 'ACCESIBILIDAD_PRIORITARIA'::zona_funcional_enum
            WHEN (cf.fila = 'A' AND numero BETWEEN 19 AND 26)
              OR (cf.fila = 'B' AND numero BETWEEN 18 AND 25) THEN 'COORDINACION_PADRINOS'::zona_funcional_enum
            WHEN (cf.fila = 'G' AND numero IN (11, 12))
              OR (cf.fila = 'H' AND numero = 12) THEN 'TRANSMISION_TECNICA'::zona_funcional_enum
            ELSE 'GENERAL'::zona_funcional_enum
        END,
        CASE
            WHEN cf.fila = 'A' AND numero BETWEEN 1 AND 26 THEN 'BLOQUEADA'::estado_ocupacion_enum
            WHEN cf.fila = 'B' AND numero BETWEEN 18 AND 25 THEN 'BLOQUEADA'::estado_ocupacion_enum
            WHEN (cf.fila = 'G' AND numero IN (11, 12)) OR (cf.fila = 'H' AND numero = 12) THEN 'BLOQUEADA'::estado_ocupacion_enum
            ELSE 'LIBRE'::estado_ocupacion_enum
        END
    FROM configuracion_filas cf
    CROSS JOIN LATERAL generate_series(cf.numero_asiento_inicial, cf.numero_asiento_final) AS numero
    ORDER BY cf.orden_visualizacion, numero;
END;
$$ LANGUAGE plpgsql;