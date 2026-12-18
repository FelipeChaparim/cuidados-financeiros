#!/bin/bash
set -euo pipefail
umask 077
: "${PGDATABASE:?}" "${RESTIC_PASSWORD_FILE:?}" "${RESTIC_REPOSITORY:?}"
[[ "$PGDATABASE" =~ ^[a-zA-Z0-9_]+$ ]]
[[ "$RESTIC_REPOSITORY" == s3:https://* ]]
cd /run/cuidados-backup
# O arquivo fica na pasta temporária privada da unidade até a conclusão.
runuser -u postgres -- env -i PATH=/usr/bin:/bin pg_dump -w -Fc --host=/var/run/postgresql --port=5432 --dbname="$PGDATABASE" > database.dump
pg_restore --list database.dump > /dev/null
sha256sum database.dump > database.dump.sha256
readlink -e /opt/cuidados/current > version.txt
test -s /opt/cuidados/current/schema.sql
sha256sum /opt/cuidados/current/schema.sql >> version.txt
compgen -G '/var/lib/cuidados/keys/key-*.xml' > /dev/null
restic backup --quiet --tag cuidados database.dump database.dump.sha256 version.txt /var/lib/cuidados/keys
echo "Backup criptografado concluído."
