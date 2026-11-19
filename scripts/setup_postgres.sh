#!/usr/bin/env bash
set -e

echo "Starting PostgreSQL configuration..."

CONF="/etc/postgresql/18/main/postgresql.conf"
HBA="/etc/postgresql/18/main/pg_hba.conf"

# Allow listening on all interfaces
sed -i "s/#listen_addresses = 'localhost'/listen_addresses = '*'/g" "$CONF"
sed -i "s/listen_addresses = 'localhost'/listen_addresses = '*'/g" "$CONF"

# Allow localhost and host connections
if ! grep -q "host all all 0.0.0.0/0 scram-sha-256" "$HBA"; then
    echo "host all all 0.0.0.0/0 scram-sha-256" >> "$HBA"
    echo "host all all ::0/0 scram-sha-256" >> "$HBA"
fi

service postgresql restart

# Create user and database if they do not exist with least privilege
DB_PASS="${ZU_DB_PASSWORD:-zu_iso_password_2026}"
su - postgres -c "psql -tc \"SELECT 1 FROM pg_roles WHERE rolname='zu_iso_user'\" | grep -q 1 || psql -c \"CREATE USER zu_iso_user WITH PASSWORD '$DB_PASS' NOSUPERUSER NOCREATEDB;\""
su - postgres -c "psql -tc \"SELECT 1 FROM pg_database WHERE datname='zu_iso_db'\" | grep -q 1 || psql -c \"CREATE DATABASE zu_iso_db OWNER zu_iso_user;\""

echo "PostgreSQL setup completed successfully."
