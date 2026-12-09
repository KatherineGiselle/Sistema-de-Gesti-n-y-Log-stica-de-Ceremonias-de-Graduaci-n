CREATE TABLE catalogo_departamentos (
    id_departamento       SERIAL PRIMARY KEY,
    nombre_departamento   VARCHAR(100) NOT NULL UNIQUE
);

CREATE TABLE catalogo_carreras (
    id_carrera         SERIAL PRIMARY KEY,
    clave_numerica     INT UNIQUE,               
    clave_carrera      VARCHAR(15) UNIQUE,        
    nombre_carrera     VARCHAR(150) NOT NULL UNIQUE,  
    nombre_corto       VARCHAR(30),                
    id_departamento    INT NOT NULL REFERENCES catalogo_departamentos(id_departamento)
);

CREATE TABLE evento_carreras (
    id_evento    INT NOT NULL REFERENCES evento(id_evento),
    id_carrera   INT NOT NULL REFERENCES catalogo_carreras(id_carrera),
    PRIMARY KEY (id_evento, id_carrera)
);

ALTER TABLE registro_importacion
    ADD COLUMN id_carrera INT REFERENCES catalogo_carreras(id_carrera);

CREATE INDEX idx_registro_importacion_carrera ON registro_importacion (id_carrera);


INSERT INTO catalogo_departamentos (nombre_departamento) VALUES
('METAL MECANICA'),
('CIENCIAS DE LA TIERRA'),
('INDUSTRIAL'),
('CENTRO DE GRADUADOS'),
('ELECTRICA Y ELECTRONICA'),
('QUIMICA Y BIOQUIMICA'),
('SISTEMAS Y COMPUTACION'),
('CIENCIAS ECONOMICO ADMINISTRATIVAS');

INSERT INTO catalogo_carreras (clave_numerica, clave_carrera, nombre_carrera, nombre_corto, id_departamento) VALUES
(55, 'IARO', 'INGENIERIA AERONAUTICA',        'ING. AERONAUTICA',     (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'METAL MECANICA')),
(9,  'IEME', 'INGENIERIA ELECTROMECANICA',    'ING. ELECTROM.',       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'METAL MECANICA')),
(56, 'IMEC', 'INGENIERIA MECANICA',           'ING. MECANICA',        (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'METAL MECANICA')),

(5,  'ARQU', 'ARQUITECTURA',                  'ARQUITECTURA',         (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS DE LA TIERRA')),
(8,  'ICIV', 'INGENIERIA CIVIL',              'ING. CIVIL',           (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS DE LA TIERRA')),
(53, 'IDIN', 'INGENIERIA EN DISEÑO INDUSTRIAL','ING. DIS INDUSTRIAL', (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS DE LA TIERRA')),

(11, 'IIND', 'INGENIERIA INDUSTRIAL',                    'ING.IND.',            (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'INDUSTRIAL')),
(97, 'IINDSP','INGENIERIA INDUSTRIAL SEMIPRESENCIAL',    'ING. INDUSTRIAL (SP)',(SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'INDUSTRIAL')),

(48, 'IAMB', 'INGENIERIA AMBIENTAL',          'ING. AMBIENTAL',       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CENTRO DE GRADUADOS')),
(40, 'INAN', 'INGENIERIA EN NANOTECNOLOGIA',  'ING. NANOTECNOLOGIA',  (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CENTRO DE GRADUADOS')),
(13, 'IQUI', 'INGENIERIA QUIMICA',            'ING. QUIMICA',         (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CENTRO DE GRADUADOS')),

(47, 'IBIO', 'INGENIERIA BIOMEDICA',          'ING. BIOMEDICA',       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'ELECTRICA Y ELECTRONICA')),
(12, 'IELC', 'INGENIERIA ELECTRONICA',        'ING. ELECTRONICA',     (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'ELECTRICA Y ELECTRONICA')),

(15, 'IBQA', 'INGENIERIA BIOQUIMICA',         'ING. BIOQUIMICA',      (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'QUIMICA Y BIOQUIMICA')),

(16, 'ISIC', 'INGENIERIA EN SISTEMAS COMPUTACIONALES',                          'ING.SIST.COMP.',       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'SISTEMAS Y COMPUTACION')),
(10, 'ITIC', 'INGENIERIA EN TECNOLOGIAS DE LA INFORMACION Y COMUNICACIONES',    'ING. TEC. D INF Y CO', (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'SISTEMAS Y COMPUTACION')),
(54, 'IINF', 'INGENIERIA INFORMATICA',                                          'ING. INFORMATICA',     (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'SISTEMAS Y COMPUTACION')),
(6,  'IINE', 'LICENCIATURA EN INFORMATICA',                                     'LIC.EN INF.',          (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'SISTEMAS Y COMPUTACION')), -- departamento supuesto

(41, 'COPU', 'CONTADOR PUBLICO',                   'CONTADOR PUBLICO',     (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS ECONOMICO ADMINISTRATIVAS')),
(7,  'LCON', 'LICENCIATURA EN CONTADURIA',         'LIC. CONTADURIA',      (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS ECONOMICO ADMINISTRATIVAS')), -- departamento supuesto
(18, 'IGEM', 'INGENIERIA EN GESTION EMPRESARIAL',  'ING. GESTION EMP.',    (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS ECONOMICO ADMINISTRATIVAS')),
(50, 'ILOG', 'INGENIERIA EN LOGISTICA',            'ING. EN LOGISTICA',    (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS ECONOMICO ADMINISTRATIVAS')),
(14, 'LADM', 'LICENCIATURA EN ADMINISTRACION',     'LIC. EN ADMON.',       (SELECT id_departamento FROM catalogo_departamentos WHERE nombre_departamento = 'CIENCIAS ECONOMICO ADMINISTRATIVAS'));

