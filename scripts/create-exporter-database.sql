-- Ejecutar conectado como administrador de PostgreSQL en el servidor destino.
-- Cambie las contraseñas antes de ejecutar y no versiona este archivo con secretos.
CREATE ROLE exporter_app LOGIN PASSWORD 'REEMPLAZAR_CON_SECRETO_LARGO';
CREATE DATABASE skaphe_exporter OWNER exporter_app;

\connect skaphe_exporter
REVOKE ALL ON DATABASE skaphe_exporter FROM PUBLIC;
GRANT CONNECT ON DATABASE skaphe_exporter TO exporter_app;
GRANT USAGE, CREATE ON SCHEMA public TO exporter_app;
