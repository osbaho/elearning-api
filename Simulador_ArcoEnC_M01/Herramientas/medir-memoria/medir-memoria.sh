#!/usr/bin/env bash
# Memoria administrada que pide cada minijuego mientras se juega (2026-12-11, DOCUMENTATION.md §15.3.14).
#
# Con el editor abierto en este proyecto, entra a Play, lanza cada paso desde el menú de pruebas y lo hace jugar
# por PuenteDePruebas. Mientras tanto, el Profiler graba cada GC.Alloc del hilo principal con su pila de
# llamadas (medir-memoria.cs). Una pila que aparece en casi todos los cuadros es código que asigna en cada cuadro.
#
# Uso (Git Bash en Windows, o bash con la CLI de Unity en el PATH):
#   Herramientas/medir-memoria/medir-memoria.sh <carpeta de salida> [m1_s1 m2_s1 ...]
# Sin pasos mide los 15 (unos 15 minutos). Deja <carpeta>/<paso>.txt: la primera línea dice cuántos cuadros
# hubo y en cuántos pidió memoria el juego; después, una línea por pila: cuadros, bytes, veces y la pila.
set -u
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROYECTO="$(cd "$AQUI/../.." && pwd)"
SALIDA="${1:?Uso: medir-memoria.sh <carpeta de salida> [pasos]}"
shift
PASOS="${*:-m1_s1 m1_s2 m1_s3 m2_s1 m2_s2 m2_s3 m3_s1 m3_s2 m3_s3 m4_s1 m4_s2 m4_s3 m5_s1 m5_s2 m5_s3}"
mkdir -p "$SALIDA"
SALIDA="$(cd "$SALIDA" && pwd)"
# En Windows la CLI está en %LOCALAPPDATA%\Unity\bin y el editor lee las rutas como C:/...
if command -v cygpath > /dev/null; then
  export PATH="$(cygpath "$LOCALAPPDATA")/Unity/bin:$PATH"
  ruta() { cygpath -m "$1"; }
else
  ruta() { echo "$1"; }
fi
U() { unity command "$@" --caller plugin --skill unity-cli --project-path "$(ruta "$PROYECTO")"; }

for paso in $PASOS; do
  sleep 12 # entre salir de Play y volver a entrar: seguidos, el editor se colgó una vez
  U clear_console > /dev/null 2>&1
  U editor_play > /dev/null 2>&1
  sleep 7
  sed -e "s|__PASO__|$paso|" -e "s|__SALIDA__|$(ruta "$SALIDA/$paso.txt")|" "$AQUI/medir-memoria.cs" > "$SALIDA/.$paso.cs"
  U eval_file --file "$(ruta "$SALIDA/.$paso.cs")" --timeout 30000 > /dev/null 2>&1
  fin=""
  for i in $(seq 1 120); do
    fin=$(U console --format json 2>/dev/null | grep -o '"message": "\[Puente\] \(fin\|no se resolvi\|tiempo agotado\)[^"]*' | head -1)
    [ -n "$fin" ] && break
    sleep 5
  done
  sleep 3
  U editor_stop > /dev/null 2>&1
  sleep 2 # la medición escribe el archivo final al salir de Play
  rm -f "$SALIDA/.$paso.cs"
  echo "== $paso: ${fin#\"message\": \"}"
  head -4 "$SALIDA/$paso.txt" 2> /dev/null || echo "(sin resultado)"
done
