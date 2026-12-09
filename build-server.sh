#!/usr/bin/env sh
# Battle for the Planes - builds the rules engine server (macOS/Linux; for Windows use build-server.bat).
set -e
cd "$(dirname "$0")"
[ -f forge/pom.xml ] || git submodule update --init --depth 1
./mvnw -B -pl server -am package -DskipTests -Dcheckstyle.skip
echo "Done: server/target/planes-server.jar"
