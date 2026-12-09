BEGIN;

CREATE TABLE IF NOT EXISTS usuario (
    id_usuario               SERIAL PRIMARY KEY,
    nombre_usuario           VARCHAR(40)  NOT NULL,
    nombre_completo          VARCHAR(120) NOT NULL,
    rol                      VARCHAR(20)  NOT NULL CHECK (rol IN ('PRINCIPAL', 'ADMINISTRADOR', 'OPERADOR')),
    hash_contrasena          VARCHAR(200) NOT NULL,
    debe_cambiar_contrasena  BOOLEAN      NOT NULL DEFAULT FALSE,
    activo                   BOOLEAN      NOT NULL DEFAULT TRUE,
    intentos_fallidos        INT          NOT NULL DEFAULT 0,
    bloqueado_hasta          TIMESTAMP    NULL,
    hash_clave_recuperacion  VARCHAR(200) NULL,
    creado_en                TIMESTAMP    NOT NULL DEFAULT now(),
    creado_por               INT          NULL REFERENCES usuario(id_usuario),
    ultimo_acceso            TIMESTAMP    NULL,
    contrasena_cambiada_en   TIMESTAMP    NOT NULL DEFAULT now()
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_usuario_nombre      ON usuario (lower(nombre_usuario));
CREATE UNIQUE INDEX IF NOT EXISTS ux_usuario_un_principal ON usuario (rol) WHERE rol = 'PRINCIPAL';

CREATE TABLE IF NOT EXISTS invitacion_usuario (
    id_invitacion  SERIAL PRIMARY KEY,
    hash_codigo    VARCHAR(100) NOT NULL UNIQUE,
    rol            VARCHAR(20)  NOT NULL CHECK (rol IN ('ADMINISTRADOR', 'OPERADOR')),
    nota           VARCHAR(120) NULL,
    creada_por     INT          NOT NULL REFERENCES usuario(id_usuario),
    creada_en      TIMESTAMP    NOT NULL DEFAULT now(),
    vence_en       TIMESTAMP    NOT NULL,
    usada_en       TIMESTAMP    NULL,
    usada_por      INT          NULL REFERENCES usuario(id_usuario),
    revocada       BOOLEAN      NOT NULL DEFAULT FALSE
);

CREATE TABLE IF NOT EXISTS bitacora_seguridad (
    id_bitacora               BIGSERIAL PRIMARY KEY,
    fecha                     TIMESTAMP   NOT NULL DEFAULT now(),
    id_usuario                INT         NULL REFERENCES usuario(id_usuario),
    nombre_usuario_intentado  VARCHAR(40) NULL,
    accion                    VARCHAR(40) NOT NULL,
    detalle                   VARCHAR(250) NULL,
    equipo                    VARCHAR(80) NULL
);
CREATE INDEX IF NOT EXISTS ix_bitacora_fecha ON bitacora_seguridad (fecha DESC);

CREATE OR REPLACE FUNCTION proteger_usuario_principal() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.rol = 'PRINCIPAL' THEN
            RAISE EXCEPTION 'La cuenta principal no se puede borrar.';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.rol = 'PRINCIPAL' AND (NEW.rol <> 'PRINCIPAL' OR NEW.activo = FALSE) THEN
        RAISE EXCEPTION 'La cuenta principal no se puede degradar ni desactivar.';
    END IF;
    IF OLD.rol <> 'PRINCIPAL' AND NEW.rol = 'PRINCIPAL' THEN
        RAISE EXCEPTION 'Solo puede existir una cuenta principal.';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS tr_proteger_usuario_principal ON usuario;
CREATE TRIGGER tr_proteger_usuario_principal
    BEFORE UPDATE OR DELETE ON usuario
    FOR EACH ROW EXECUTE FUNCTION proteger_usuario_principal();

COMMIT;

-- Verificación: debe dar  3 | 1 | 0
SELECT
  (SELECT count(*) FROM information_schema.tables
    WHERE table_name IN ('usuario', 'invitacion_usuario', 'bitacora_seguridad'))     AS tablas,
  (SELECT count(*) FROM pg_trigger WHERE tgname = 'tr_proteger_usuario_principal')   AS proteccion,
  (SELECT count(*) FROM usuario)                                                     AS usuarios;
