SELECT poblar_catalogo_butacas()
 WHERE NOT EXISTS (SELECT 1 FROM catalogo_butacas);

-- Verificación: debe dar 535
SELECT count(*) AS butacas FROM catalogo_butacas;
